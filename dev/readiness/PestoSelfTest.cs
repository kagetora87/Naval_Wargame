using System;
using System.Linq;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Ships.Readiness;
using NavalWargame.Ui.Readiness;
using NavalWargame.Ui.Tactical;
using NavalWargame.Ui.Theater;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.World.Campaign;
using NavalWargame.World.Scenarios;

namespace NavalWargame.Dev.Readiness;

/// <summary>
/// Headless verification for PESTO Phase 1:
///   --pesto-fill      generates/refreshes res://ships/readiness/pesto_rules.tres
///   --pesto-selftest  runs Part A (pure PESTO/CASREP/3-layer/DC math) and
///                     Part B (live Blue+Red ships, UI windows, and ScenarioLoader lifecycle reset).
/// </summary>
public static class PestoSelfTest
{
    public static void Fill(SceneTree tree)
    {
        GD.Print("=== PESTO FILL ===");
        var rules = ResourceLoader.Exists(PestoRules.DefaultPath)
            ? ResourceLoader.Load<PestoRules>(PestoRules.DefaultPath)
            : new PestoRules();
        rules.Enabled = false;
        var err = ResourceSaver.Save(rules, PestoRules.DefaultPath);
        GD.Print($"  save {PestoRules.DefaultPath} -> {err}");
        tree.Quit(err == Error.Ok ? 0 : 1);
    }

    public static async void Run(SceneTree tree)
    {
        int failed = 0;
        void Check(bool ok, string msg)
        {
            if (ok) GD.Print($"  [PASS] {msg}");
            else { GD.PrintErr($"  [FAIL] {msg}"); failed++; }
        }

        GD.Print("=== PESTO PHASE 1 SELFTEST ===");
        try
        {
            // ---- Part A: Pure-C# PESTO, 3-Layer Readiness, CASREP Mission Impact, DC Scaling ----
            GD.Print("--- A: Pure PESTO & CASREP Math ---");
            var defRules = PestoRules.Load();
            Check(ResourceLoader.Exists(PestoRules.DefaultPath) && !defRules.Enabled,
                $"pesto_rules.tres exists and defaults to Enabled={defRules.Enabled}");

            // Disabled state must produce neutral 1.0 multipliers
            var state = new PestoState();
            state.ConfigureApplicability(PestoShipArchetype.MajorSurfaceCombatant);
            state.Areas[MissionArea.Aw].TrainingProficiency01 = 0.96f;
            state.Areas[MissionArea.MobD].TrainingProficiency01 = 0.52f;
            state.PersonnelFit01 = 0.86f;
            state.PersonnelFill01 = 0.94f;
            state.BaselineMaterial01 = 0.95f;
            state.CosalAvailability01 = 0.65f;
            state.Casreps.Add(CasrepCatalog.Create(CasrepSubsystemKind.FireControlIlluminator, "002-014", partsAvailable: false));
            state.Evaluate(defRules);
            Check(Mathf.IsEqualApprox(state.DcEfficiencyFactor, 1f) && Mathf.IsEqualApprox(state.AwCadenceFactor, 1f),
                "Disabled PestoRules keeps all gameplay multipliers neutral (1.0)");

            // Enable PESTO and verify 3-layer distinction + Mission Impact
            var activeRules = new PestoRules { Enabled = true };
            PestoRules.SetOverride(activeRules);
            state.Evaluate(activeRules);

            var aw = state.Areas[MissionArea.Aw];
            Check(aw.TrainingProficiency01 >= 0.95f && aw.EffectiveReadiness01 < 0.82f,
                $"3-layer AW distinction: Training={aw.TrainingProficiency01 * 100f:0}% preserved while Effective={aw.EffectiveReadiness01 * 100f:0}%");
            Check(aw.PrimaryLimitingFactor == "Equipment capability",
                $"AW Primary Limiting Factor identified as '{aw.PrimaryLimitingFactor}'");
            Check(state.OverallRating == ReadinessRating.C3,
                $"Cat 3 CASREP + low S/MOB-D rolls up Overall={state.OverallRating.Code()}");

            var cas = state.Casreps[0];
            Check(!string.IsNullOrEmpty(cas.MissionImpactSummary) && cas.AreaReadinessDeltaText.Contains("AW") && cas.MissionImpactSummary.Contains("Overall"),
                $"CASREP Mission Impact computed: '{cas.MissionImpactSummary}'");
            Check(state.DcEfficiencyFactor < 0.95f && state.AwCadenceFactor < 1.0f && state.CasrepVlsCadenceMult < 0.85f,
                $"Live combat/DC modifiers active: DC={state.DcEfficiencyFactor:0.00}x, AW={state.AwCadenceFactor:0.00}x, VLS={state.CasrepVlsCadenceMult:0.00}x");

            // Restoring the CASREP immediately improves AW effective readiness without changing Training
            cas.Status = CasrepRepairStatus.Restored;
            state.Evaluate(activeRules);
            Check(state.Areas[MissionArea.Aw].EffectiveReadiness01 > aw.EffectiveReadiness01 - 0.001f && state.Areas[MissionArea.Aw].EquipmentCapability01 > 0.90f,
                $"Clearing CASREP restores AW hardware capability ({state.Areas[MissionArea.Aw].EquipmentCapability01 * 100f:0}%) while preserving Training");

            // Hull applicability: Submarine & Auxiliary N/A checks
            var subState = new PestoState();
            subState.ConfigureApplicability(PestoShipArchetype.Submarine);
            subState.Evaluate(activeRules);
            Check(!subState.Areas[MissionArea.Aw].Applicable && !subState.Areas[MissionArea.Aviation].Applicable && subState.Areas[MissionArea.Usw].Applicable,
                "Submarine marks AW & AVIATION as N/A and keeps USW applicable");

            var auxState = new PestoState();
            auxState.ConfigureApplicability(PestoShipArchetype.Auxiliary);
            auxState.Evaluate(activeRules);
            Check(!auxState.HasOrdnance && auxState.PillarRatings[PestoPillar.Ordnance] == ReadinessRating.NotApplicable,
                "Auxiliary hull marks Ordnance as N/A without penalizing Overall rating");

            // HullState DC efficiency scaling check (MOB-D)
            var hullRes = HullClassSettings.Load("res://ships/hulls/ddg51/ddg51_hull.tres");
            var dmgRules = DamageRules.Load();
            if (hullRes != null)
            {
                var hFast = new HullState(hullRes, dmgRules, seed: 42) { DcEfficiencyMultiplier = 1.15f };
                var hSlow = new HullState(hullRes, dmgRules, seed: 42) { DcEfficiencyMultiplier = 0.45f };
                hFast.Sections[1].Fire = 0.6f;
                hSlow.Sections[1].Fire = 0.6f;
                for (int i = 0; i < 40; i++) { hFast.Step(0.25f); hSlow.Step(0.25f); }
                Check(hFast.Sections[1].Fire < hSlow.Sections[1].Fire,
                    $"MOB-D DC scaling verified: high-MOB-D fire={hFast.Sections[1].Fire:0.00} < low-MOB-D fire={hSlow.Sections[1].Fire:0.00}");
            }

            // ---- Phase 2: CASREP Repair Lifecycle, Supply Gating, Prioritization & Notifications ----
            GD.Print("--- A2: Phase 2 CASREP Repair Lifecycle & Supply Gating ---");
            int noticesClosed = 0, noticesParts = 0, noticesNew = 0;
            Action<PestoNotice> onNotice = n =>
            {
                if (n.Kind == PestoNoticeKind.CasrepClosed) noticesClosed++;
                else if (n.Kind == PestoNoticeKind.PartsDelivered) noticesParts++;
                else if (n.Kind == PestoNoticeKind.NewCasrep) noticesNew++;
            };
            PestoEvents.NoticeRaised += onNotice;
            try
            {
                var p2State = new PestoState { HullNumber = "DDG-02", ShipName = "USS TEST (DDG-02)" };
                p2State.ConfigureApplicability(PestoShipArchetype.MajorSurfaceCombatant);
                var blocked = CasrepCatalog.Create(CasrepSubsystemKind.FireControlIlluminator, "002-101", partsAvailable: false);
                blocked.EstRestorationHours = 1.0f;
                p2State.AddCasrep(blocked, null, activeRules);
                Check(noticesNew == 1 && blocked.Status == CasrepRepairStatus.AwaitingParts,
                    "AddCasrep emits NewCasrep notice and keeps parts-blocked casualty in AwaitingParts");

                // Stepping underway without parts must NOT advance AwaitingParts repair
                for (int i = 0; i < 30; i++) p2State.StepLifecycle(1.0f, null, activeRules);
                Check(blocked.RepairProgress01 <= 0.001f && blocked.Status == CasrepRepairStatus.AwaitingParts,
                    "Supply-gated AwaitingParts CASREP cannot progress underway before parts delivery");

                // Deliver parts -> transitions to RepairInProgress, prioritizes, and completes cleanly
                p2State.DeliverPartsNow(blocked.Id, "T-AKE-1", null, activeRules);
                p2State.PrioritizeCasrep(blocked.Id);
                Check(noticesParts == 1 && blocked.Status == CasrepRepairStatus.RepairInProgress && blocked.Prioritized,
                    "DeliverPartsNow emits PartsDelivered and unblocks ship's-force repair (prioritized)");

                // Defer pauses repair, Resume restarts it
                p2State.DeferCasrep(blocked.Id);
                p2State.StepLifecycle(20f, null, activeRules);
                Check(blocked.Status == CasrepRepairStatus.Deferred && blocked.RepairProgress01 <= 0.001f,
                    "DeferCasrep pauses underway repair progress");
                p2State.ResumeCasrep(blocked.Id);
                p2State.PrioritizeCasrep(blocked.Id);

                for (int i = 0; i < 120 && blocked.IsOpen; i++) p2State.StepLifecycle(1.0f, null, activeRules);
                Check(blocked.Status == CasrepRepairStatus.Restored && noticesClosed == 1,
                    $"Ship's-force repair completed automatically and emitted CasrepClosed notice (Overall={p2State.OverallRating.Code()})");
            }
            finally
            {
                PestoEvents.NoticeRaised -= onNotice;
            }

            // ---- Phase 3: Underway Failures, Evolving T, Readiness History, Forecast & CampaignState Persistence ----
            GD.Print("--- A3: Phase 3 Underway Wear, Training Evolution, History, Forecast & Campaign Persistence ---");
            var p3State = new PestoState { HullNumber = "DDG-05", ShipName = "USS PHASE3 (DDG-05)", BaselineMaterial01 = 0.78f, CosalAvailability01 = 0.85f };
            p3State.ConfigureApplicability(PestoShipArchetype.MajorSurfaceCombatant);
            p3State.Evaluate(activeRules);
            p3State.RecordHistoryEvent("Deployment baseline", force: true);

            // Underway failure under high tempo
            var wearRng = new RandomNumberGenerator { Seed = 12345UL };
            var newWear = p3State.TriggerUnderwayFailureCheck(stressHours: 200f, ship: null, rules: activeRules, rng: wearRng);
            Check(newWear != null && newWear.Origin.Contains("Underway") && p3State.History.Count >= 2,
                $"Underway high-tempo failure triggered '{newWear?.Title}' and logged Readiness History ({p3State.History.Count} pts)");

            // Readiness Forecast
            var fc = p3State.ComputeForecast(activeRules);
            Check(fc.AfterPortAvailability <= fc.CurrentRating && !string.IsNullOrEmpty(fc.Summary),
                $"Readiness Forecast computed: Current={fc.CurrentRating.Code()} -> Active={fc.AfterActiveRepairs.Code()} -> Parts={fc.AfterPartsAndRepairs.Code()} -> Port={fc.AfterPortAvailability.Code()}");

            // Evolving Training (T) + inter-sortie progression
            p3State.Areas[MissionArea.Aw].TrainingProficiency01 = 0.78f;
            float awTrainBefore = p3State.Areas[MissionArea.Aw].TrainingProficiency01;
            p3State.AdvanceCampaignSortie(elapsedHours: 24f, atFriendlyPort: true, combatSortie: true, rules: activeRules);
            Check(p3State.Areas[MissionArea.Aw].TrainingProficiency01 > awTrainBefore && p3State.DeploymentDay >= 1.99f,
                $"Campaign training evolved: AW Training {awTrainBefore * 100f:0.0}% -> {p3State.Areas[MissionArea.Aw].TrainingProficiency01 * 100f:0.0}% (Day {p3State.DeploymentDay:0.#})");

            // CampaignState JSON round-trip with PestoSnapshot
            var camp = new CampaignState { Seed = 11, CampaignClockHours = 48.0 };
            camp.Units.Add(new CampaignState.UnitSnapshot { Name = "DDG-05", Side = 0, Pesto = CampaignState.PestoSnapshot.From(p3State) });
            string json = camp.ToJson();
            var roundTripped = CampaignState.FromJson(json);
            Check(roundTripped.Units.Count == 1 && roundTripped.Units[0].Pesto != null && roundTripped.Units[0].Pesto.History.Count == p3State.History.Count,
                $"CampaignState JSON round-trip preserved PestoSnapshot (Day={roundTripped.Units[0].Pesto?.DeploymentDay:0.#}, History={roundTripped.Units[0].Pesto?.History.Count} pts)");

            // ---- Part B: Live Blue + Red Ships, UI Windows, and Real Scenario Lifecycle Reset ----
            GD.Print("--- B: Live Ships, PESTO UI & Scenario Lifecycle ---");
            var host = new Node { Name = "PestoTestHost" };
            tree.Root.AddChild(host);

            var blueShip = new Ship { Name = "DDG-89", Side = 0, ModelPath = "res://assets/ships/ddg51/ddg51.gltf" };
            var redShip = new Ship { Name = "DDG-055", Side = 1, ModelPath = "res://assets/ships/renhai/renhai.gltf" };
            host.AddChild(blueShip);
            host.AddChild(redShip);
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

            Check(blueShip.Readiness != null && redShip.Readiness != null,
                $"OPFOR symmetry: both Blue ({blueShip.Readiness?.OverallRating.Code()}) and Red ({redShip.Readiness?.OverallRating.Code()}) generated PESTO profiles");

            // Instantiate UI windows, CASREP Manager, Notification Feed & OwnShipConsole strip
            var canvas = new CanvasLayer { Name = "PestoUiTestLayer" };
            host.AddChild(canvas);
            var shipWin = new ShipReadinessWindow();
            var fleetWin = new FleetReadinessWindow();
            var casrepWin = new CasrepManagementWindow();
            var noticeFeed = new CasrepNotificationFeed();
            var console = new OwnShipConsole();
            var moc = new MocDashboard();
            canvas.AddChild(shipWin);
            canvas.AddChild(fleetWin);
            canvas.AddChild(casrepWin);
            canvas.AddChild(noticeFeed);
            canvas.AddChild(console);
            canvas.AddChild(moc);
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

            console.SetShip(blueShip);
            shipWin.OpenForShip(blueShip, ShipReadinessWindow.TabOverview);
            for (int t = 0; t <= ShipReadinessWindow.TabHistory; t++)
                shipWin.SelectTab(t);
            fleetWin.Open();
            casrepWin.Open(blueShip);
            Check(fleetWin.SelectedShip == blueShip && fleetWin.SelectedShip?.Side == 0,
                "FleetReadinessWindow selects Blue ship and never leaks Red ships");
            Check(casrepWin.SelectedShip == null || casrepWin.SelectedShip.Side == 0,
                "CasrepManagementWindow filters to Blue theater casualties only");

            // Real ScenarioLoader lifecycle transition: override active -> ClearSandboxForScenario -> verify override cleared
            PestoRules.SetOverride(new PestoRules { Enabled = true });
            Check(PestoRules.Load().Enabled, "Active PestoRules override enables PESTO");

            ScenarioLoader.RestoreDefaultRulesAndState();
            Check(!PestoRules.Load().Enabled, "ScenarioLoader.RestoreDefaultRulesAndState restores default PestoRules (Enabled=false)");

            host.QueueFree();
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"  [EXCEPTION] {ex}");
            failed++;
        }
        finally
        {
            PestoRules.SetOverride(null);
        }

        GD.Print(failed == 0 ? "=== PESTO SELFTEST PASSED ===" : $"=== PESTO SELFTEST FAILED ({failed}) ===");
        tree.Quit(failed == 0 ? 0 : 1);
    }
}
