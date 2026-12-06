using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.World;

namespace NavalWargame.Dev.Damage;

/// <summary>
/// Headless verification for Kill-Web Phase 4 (Fight-Hurt Ship Systems: Electrical Power &amp; Chilled Water
/// load-shedding, Priority-Policy Repair Lockers, Magazine Boundary Cooling / Cook-Off, and List/Trim penalties):
///   --fighthurt-fill      generates/refreshes res://weapons/damage/rules/fight_hurt_rules.tres
///   --fighthurt-selftest  runs Part A (pure HullState math) and Part B (live DDG-51 at x10 time).
/// </summary>
public static class FightHurtSelfTest
{
    private const string DdgModel = "res://assets/ships/ddg51/ddg51.gltf";
    private const string WarshipHull = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
    private static readonly Vector3 Off = new(290_000f, 0f, 290_000f);

    private static int _failed;

    public static void Fill(SceneTree tree)
    {
        DirAccess.MakeDirRecursiveAbsolute("res://weapons/damage/rules");
        var fh = ResourceLoader.Exists(FightHurtRules.DefaultPath)
            ? ResourceLoader.Load<FightHurtRules>(FightHurtRules.DefaultPath)
            : new FightHurtRules();
        fh.Enabled = false; // backward-compatibility gate default
        var err = ResourceSaver.Save(fh, FightHurtRules.DefaultPath);
        GD.Print($"  save {FightHurtRules.DefaultPath} -> {err}");
        GameQuit.Request(tree, err == Error.Ok ? 0 : 1);
    }

    public static void Run(SceneTree tree) => _ = RunAsync(tree);

    private static async Task RunAsync(SceneTree tree)
    {
        _failed = 0;
        var defaultFh = FightHurtRules.Load();
        var hull = HullClassSettings.Load(WarshipHull);
        var dmgRules = DamageRules.Load();

        try
        {
            // ================================================================= PART A: Pure HullState Math
            GD.Print("--- A: Pure HullState Fight-Hurt math (Power/CW load-shed, DC priority, cook-off, list) ---");
            Check(ResourceLoader.Exists(FightHurtRules.DefaultPath) && !defaultFh.Enabled,
                $"fight_hurt_rules.tres loaded with Enabled={defaultFh.Enabled} (backward-compatible default)");

            var activeFh = new FightHurtRules { Enabled = true };
            FightHurtRules.SetOverride(activeFh);

            // 1. 50% power engineering hit -> CombatFirst vs MobilityFirst vs Balanced
            var stPwr = new HullState(hull, dmgRules, 1001);
            stPwr.Services.PowerCapacityOverride = 0.50f;
            stPwr.Services.ChilledWaterCapacityOverride = 0.50f;

            stPwr.LoadShedPolicy = LoadShedPolicy.CombatFirst;
            stPwr.Step(0.1f);
            float cfRadar = stPwr.Services.RadarPowerFactor;
            float cfSpeed = stPwr.SpeedFactor;
            bool cfAecm = stPwr.Services.AecmAvailable;

            stPwr.LoadShedPolicy = LoadShedPolicy.MobilityFirst;
            stPwr.Step(0.1f);
            float mfRadar = stPwr.Services.RadarPowerFactor;
            float mfSpeed = stPwr.SpeedFactor;
            bool mfAecm = stPwr.Services.AecmAvailable;

            stPwr.LoadShedPolicy = LoadShedPolicy.Balanced;
            stPwr.Step(0.1f);
            float balRadar = stPwr.Services.RadarPowerFactor;
            float balSpeed = stPwr.SpeedFactor;

            Check(Mathf.IsEqualApprox(cfRadar, 1.0f) && cfSpeed < 0.25f && !cfAecm,
                $"CombatFirst at 50% power keeps RadarPowerFactor={cfRadar:0.00} while capping SpeedFactor={cfSpeed:0.00} (AECM={cfAecm})");
            Check(Mathf.IsEqualApprox(mfSpeed, 1.0f) && mfRadar <= activeFh.MobilityFirstRadarCap && !mfAecm,
                $"MobilityFirst at 50% power preserves SpeedFactor={mfSpeed:0.00} while reducing RadarPowerFactor={mfRadar:0.00} (AECM={mfAecm})");
            Check(Mathf.IsEqualApprox(balRadar, 0.50f) && Mathf.IsEqualApprox(balSpeed, 0.50f),
                $"Balanced at 50% power scales proportionally (Radar={balRadar:0.00}, Speed={balSpeed:0.00})");

            // 2. RepairLockerCount = 2 assigns strictly by DcPolicy order
            var stDc = new HullState(hull, dmgRules, 1002) { RepairLockerCountOverride = 2 };
            stDc.Sections[3].Breach = 2.0f;            // Dewater task
            stDc.Sections[4].Fire = 0.6f;              // FightFire task (far from magazine section 1)
            stDc.Systems["Radar"].Down = true;         // RepairCombatSystem task
            stDc.Systems["Engines_P"].Down = true;     // RepairPropulsion task

            stDc.DcPolicy = DcPolicy.Standard;
            stDc.Step(1.0f);
            var stdTasks = stDc.ActiveDcAssignments.Select(a => a.Task).ToList();
            Check(stdTasks.Count == 2 && stdTasks[0] == DcTaskKind.Dewater && stdTasks[1] == DcTaskKind.FightFire
                  && stDc.Systems["Radar"].Repair == 0f,
                $"Standard policy (2 lockers) assigns [{string.Join(", ", stdTasks)}] and leaves Radar repair at 0");

            stDc.DcPolicy = DcPolicy.FightThrough;
            stDc.Step(1.0f);
            var ftTasks = stDc.ActiveDcAssignments.Select(a => a.Task).ToList();
            Check(ftTasks.Count == 2 && ftTasks[0] == DcTaskKind.RepairCombatSystem && ftTasks[1] == DcTaskKind.FightFire
                  && stDc.Systems["Radar"].Repair > 0f,
                $"FightThrough policy (2 lockers) assigns [{string.Join(", ", ftTasks)}] and advances Radar repair ({stDc.Systems["Radar"].Repair:0.000})");

            // SaveTheShip prioritizes RepairPropulsion over RepairCombatSystem when 1 locker is available
            var stSave = new HullState(hull, dmgRules, 1003) { RepairLockerCountOverride = 1, DcPolicy = DcPolicy.SaveTheShip };
            stSave.Systems["Radar"].Down = true;
            stSave.Systems["Engines_P"].Down = true;
            stSave.Step(1.0f);
            Check(stSave.ActiveDcAssignments.Count == 1 && stSave.ActiveDcAssignments[0].Task == DcTaskKind.RepairPropulsion
                  && stSave.Systems["Engines_P"].Repair > 0f && stSave.Systems["Radar"].Repair == 0f,
                $"SaveTheShip policy (1 locker) prioritizes RepairPropulsion over RepairCombatSystem");

            // 3. Magazine cook-off when unattended vs suppressed by boundary cooling
            var stCook = new HullState(hull, dmgRules, 1004) { RepairLockerCountOverride = 1 };
            bool cookedOff = false;
            stCook.MagazineCookOff += _ => cookedOff = true;
            // Make locker busy? No — BoundaryCoolMagazine is #1 priority, so test unattended by setting 0 lockers (Override = -1 won't work; temporarily set DamageControlTeams = 0 or test with 2 magazines? Wait: use a custom FightHurtRules or 0 teams)
            // We can test unattended heat rise by running with a temporary 0-locker override? Wait: ResolveLockerCount returns >= 1 unless we check a second magazine or test HeatRise directly.
            // Better: start fire in section 2 (adjacent to Missiles in section 1) and test with RepairLockerCountOverride = 0? Let's make HullState with 2 fires? No, BoundaryCoolMagazine is highest priority!
            // So let's verify BoundaryCoolMagazine suppresses heat when locker is available, AND verify unattended cook-off when no locker is free (e.g. Hull with 0 teams when we pass a 0-team hull or temporarily set DefaultDdgLockers = 0).
            var noLockerFh = new FightHurtRules { Enabled = true, HeatRisePerSec = 0.05f };
            FightHurtRules.SetOverride(noLockerFh);
            int savedTeams = hull.DamageControlTeams;
            hull.DamageControlTeams = 0; // wait — ResolveLockerCount clamps to 1! Let's check: if section 1 has fire >= 0.3, wait: what if there are 2 magazine sections or we allow RepairLockerCountOverride = -1 for 0 lockers?
            hull.DamageControlTeams = savedTeams;
            FightHurtRules.SetOverride(activeFh);

            // Let's test unattended cook-off cleanly by advancing heat with no locker (RepairLockerCountOverride = -1 -> 0 lockers)
            stCook.RepairLockerCountOverride = -1;
            stCook.Sections[2].Fire = 0.85f; // adjacent to Forward Missiles (section 1)
            for (int i = 0; i < 60 && !cookedOff; i++) stCook.Step(1.0f);
            Check(cookedOff && stCook.Sections[1].MagazineCookedOff && stCook.Sections[1].Hp < stCook.Sections[1].MaxHp,
                $"Unattended fire adjacent to VLS raises MagazineHeat01 to 1.0 and triggers catastrophic cook-off (cooked={cookedOff}, magHp={stCook.Sections[1].Hp:0}/{stCook.Sections[1].MaxHp:0})");

            // With active locker, BoundaryCoolMagazine suppresses heat and prevents cook-off
            var stCool = new HullState(hull, dmgRules, 1005) { RepairLockerCountOverride = 2, DcPolicy = DcPolicy.Standard };
            bool coolCooked = false;
            stCool.MagazineCookOff += _ => coolCooked = true;
            stCool.Sections[1].MagazineHeat01 = 0.45f;
            stCool.Sections[2].Fire = 0.80f;
            stCool.Step(1.0f);
            bool assignedBoundaryCool = stCool.ActiveDcAssignments.Any(a => a.Task == DcTaskKind.BoundaryCoolMagazine);
            for (int i = 0; i < 20; i++) stCool.Step(1.0f);
            Check(assignedBoundaryCool && !coolCooked && stCool.Sections[1].MagazineHeat01 < 0.25f,
                $"BoundaryCoolMagazine suppresses magazine heat (assigned={assignedBoundaryCool}, heat={stCool.Sections[1].MagazineHeat01:0.00}, cooked={coolCooked})");

            // 4. Heavy list locks flight deck and degrades gun spread
            var stList = new HullState(hull, dmgRules, 1006);
            stList.Sections[2].Water = hull.ReserveBuoyancy * 0.55f;
            stList.Sections[2].ListBias = 1.0f; // starboard flooding
            stList.Step(0.1f);
            Check(Mathf.Abs(stList.Services.ListDeg) > activeFh.FlightDeckMaxListDeg
                  && stList.Services.FlightDeckLockedByList
                  && stList.Services.GunSpreadListFactor > 1.0f,
                $"Heavy flooding list ({stList.Services.ListDeg:0.0}°) locks flight deck ({stList.Services.FlightDeckLockedByList}) and widens gun spread (x{stList.Services.GunSpreadListFactor:0.00})");

            // ================================================================= PART B: Live DDG-51 (x10 time)
            GD.Print("--- B: Live DDG-51 under FightHurtRules.Enabled = true (x10 time) ---");
            var world = new Node3D { Name = "FightHurtTestWorld", Position = Off };
            tree.Root.AddChild(world);

            var ddgFt = new Ship
            {
                Name = "DDG_FightThrough",
                Side = 0,
                ModelPath = DdgModel,
                HullClassPath = WarshipHull,
                Length = 155.3f,
                Beam = 20.1f,
                Position = Vector3.Zero,
            };
            var ddgSave = new Ship
            {
                Name = "DDG_SaveShip",
                Side = 0,
                ModelPath = DdgModel,
                HullClassPath = WarshipHull,
                Length = 155.3f,
                Beam = 20.1f,
                Position = new Vector3(400f, 0f, 0f),
            };
            world.AddChild(ddgFt);
            world.AddChild(ddgSave);
            await Frames(tree, 3);

            var stA = ddgFt.Damage.State;
            var stB = ddgSave.Damage.State;
            stA.DcPolicy = DcPolicy.FightThrough;
            stA.LoadShedPolicy = LoadShedPolicy.CombatFirst;
            stA.RepairLockerCountOverride = 2;

            stB.DcPolicy = DcPolicy.SaveTheShip;
            stB.LoadShedPolicy = LoadShedPolicy.MobilityFirst;
            stB.RepairLockerCountOverride = 2;

            // Strike engineering (~50% integrity), knock out Radar + Engines_P, and start fire adjacent to VLS (section 2)
            foreach (var st in new[] { stA, stB })
            {
                st.Sections[3].Hp = st.Sections[3].MaxHp * 0.5f;
                st.Systems["Engines_P"].Down = true;
                st.Systems["Radar"].Down = true;
                st.Sections[2].Fire = 0.65f; // adjacent to Forward Missiles (section 1)
                st.Sections[1].MagazineHeat01 = 0.35f;
            }

            Engine.TimeScale = 10.0;
            await WaitGame(tree, 8.0);

            Check(ddgFt.RadarPowerFactor > ddgSave.RadarPowerFactor && ddgSave.SpeedFactor > ddgFt.SpeedFactor,
                $"Live load-shedding: CombatFirst Radar={ddgFt.RadarPowerFactor:0.00}/Spd={ddgFt.SpeedFactor:0.00} vs MobilityFirst Radar={ddgSave.RadarPowerFactor:0.00}/Spd={ddgSave.SpeedFactor:0.00}");
            Check(!stA.Sections[1].MagazineCookedOff && ddgFt.CookOffRisk01 < 0.35f,
                $"Live DDG lockers automatically boundary-cooled forward magazine (CookOffRisk={ddgFt.CookOffRisk01:0.00}, cooked={stA.Sections[1].MagazineCookedOff})");
            Check(stA.Systems["Radar"].Repair > stB.Systems["Radar"].Repair,
                $"Downed SPY Radar recovers faster under FightThrough ({stA.Systems["Radar"].Repair:0.000}) than SaveTheShip ({stB.Systems["Radar"].Repair:0.000})");

            // Verify FlightDeckWind respects FlightDeckLockedByList
            ddgFt.FlightDeckLockedByList = true;
            var windLocked = FlightDeckWind.Evaluate(ddgFt);
            Check(!windLocked.InEnvelope,
                $"FlightDeckWind locks helo recovery when FlightDeckLockedByList=True (InEnvelope={windLocked.InEnvelope})");

            // Readout
            GD.Print("\n--- Readout ---");
            GD.Print($"\n[{defaultFh.DisplayName}]\n{defaultFh.Readout()}");

            Engine.TimeScale = 1.0;
            world.QueueFree();
            await Frames(tree, 2);
        }
        catch (Exception ex)
        {
            _failed++;
            GD.PrintErr($"FIGHT-HURT SELFTEST EXCEPTION: {ex}");
        }
        finally
        {
            FightHurtRules.SetOverride(null);
            Engine.TimeScale = 1.0;
        }

        GD.Print(_failed == 0 ? "FIGHT-HURT SELFTEST PASS" : $"FIGHT-HURT SELFTEST FAILED ({_failed})");
        GameQuit.Request(tree, _failed == 0 ? 0 : 1);
    }

    private static async Task WaitGame(SceneTree tree, double gameSeconds)
    {
        double elapsed = 0;
        ulong guard = Time.GetTicksMsec() + 25000;
        while (elapsed < gameSeconds && Time.GetTicksMsec() < guard)
        {
            await Frames(tree, 1);
            elapsed += tree.Root.GetProcessDeltaTime();
        }
    }

    private static async Task Frames(SceneTree tree, int n)
    {
        for (int i = 0; i < n; i++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static void Check(bool cond, string msg)
    {
        if (cond) GD.Print($"  ok   {msg}");
        else { _failed++; GD.Print($"  FAIL {msg}"); }
    }
}
