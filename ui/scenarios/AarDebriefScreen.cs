using System;
using System.Linq;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Readiness;
using NavalWargame.Ui.Readiness;
using NavalWargame.Ui.Tactical;
using NavalWargame.Ui.Theater;
using NavalWargame.World.Scenarios;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Scenarios;

/// <summary>
/// Post-Mission War-College Tactical Debrief displaying:
/// <list type="bullet">
///   <item>Mission Result (<c>VICTORY</c> / <c>PARTIAL</c> / <c>DEFEAT</c>) and overall War-College Grade (<c>A–F</c> / 0–100).</item>
///   <item>4-bar score breakdown: <c>Mission</c> (40), <c>ROE</c> (20), <c>Magazine Efficiency</c> (20), <c>EMCON &amp; Logistics</c> (20).</item>
///   <item>Objective states, evaluator notes, and casualty/expenditure ledger.</item>
///   <item>One-click <c>OPEN AAR REPLAY (CIC / GOD VIEW)</c> launching <see cref="AarReplayBar"/>.</item>
/// </list>
/// </summary>
public partial class AarDebriefScreen : Control
{
    public AarReplayBar TargetAarReplayBar { get; set; }
    public string ReplayJsonPath { get; set; } = "";

    public event Action OpenAarReplayRequested;
    public event Action ReturnToBrowserRequested;
    public event Action Closed;

    private ScenarioDefinition _scenario;
    private ObjectiveEvaluator _evaluator;
    private DoctrineGradeReport _report;
    private double _elapsedSec;

    private Label _titleLbl;
    private Label _elapsedLbl;
    private Label _resultLbl;
    private PanelContainer _resultBadge;
    private Label _gradeLetterLbl;
    private Label _gradeScoreLbl;
    private PanelContainer _gradeMedallion;

    private VBoxContainer _barsBox;
    private VBoxContainer _objectivesBox;
    private VBoxContainer _ledgerBox;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        ProcessMode = ProcessModeEnum.Always;
        Theme = S.GetBaseTheme();
        BuildUi();
        if (_report != null)
            Populate();
    }

    public void SetDebrief(
        ScenarioDefinition scenario,
        ObjectiveEvaluator evaluator,
        DoctrineGradeReport report,
        double elapsedSec = 0)
    {
        _scenario = scenario;
        _evaluator = evaluator;
        _report = report ?? new DoctrineGradeReport();
        _elapsedSec = elapsedSec > 0 ? elapsedSec : evaluator?.ElapsedSec ?? 0;
        if (_titleLbl != null)
            Populate();
    }

    private void BuildUi()
    {
        var backdrop = new ColorRect
        {
            Color = new Color(0.014f, 0.022f, 0.036f, 0.88f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        backdrop.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var frame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(1180, 720),
            MouseFilter = MouseFilterEnum.Stop,
        };
        frame.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 4, 18));
        center.AddChild(frame);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 12);
        frame.AddChild(root);

        // Top Result + War-College Grade Medallion
        var topRow = new HBoxContainer();
        topRow.AddThemeConstantOverride("separation", 16);

        var leftTop = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        leftTop.AddThemeConstantOverride("separation", 4);
        leftTop.AddChild(S.MakeSectionHeader($"{S.GameShortTitle}  /  POST-MISSION TACTICAL DEBRIEF", S.CommandCyan));
        _titleLbl = S.MakeHeading("OPERATION SUMMARY", 22, S.TextPrimary, bold: true);
        _elapsedLbl = S.MakeMonoLabel("SORTIE DURATION: 00:00", 12, S.TextMuted);
        leftTop.AddChild(_titleLbl);
        leftTop.AddChild(_elapsedLbl);

        var badgeRow = new HBoxContainer();
        _resultBadge = new PanelContainer { CustomMinimumSize = new Vector2(160, 32) };
        _resultLbl = S.MakeHeading("VICTORY", 16, S.StatusReady, bold: true);
        _resultLbl.HorizontalAlignment = HorizontalAlignment.Center;
        _resultLbl.VerticalAlignment = VerticalAlignment.Center;
        _resultBadge.AddChild(_resultLbl);
        badgeRow.AddChild(_resultBadge);
        leftTop.AddChild(badgeRow);
        topRow.AddChild(leftTop);

        _gradeMedallion = new PanelContainer { CustomMinimumSize = new Vector2(170, 108) };
        _gradeMedallion.AddThemeStyleboxOverride("panel", S.PanelBox(S.StatusReady, S.PanelHeaderBg, 4, 8));
        var medCol = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        medCol.AddThemeConstantOverride("separation", 0);
        var medHdr = S.MakeSectionHeader("TACTICAL GRADE", S.TextMuted);
        medHdr.HorizontalAlignment = HorizontalAlignment.Center;
        _gradeLetterLbl = S.MakeHeading("A", 42, S.StatusReady, bold: true);
        _gradeLetterLbl.HorizontalAlignment = HorizontalAlignment.Center;
        _gradeScoreLbl = S.MakeMonoLabel("100.0 / 100", 12, S.TextPrimary, medium: true);
        _gradeScoreLbl.HorizontalAlignment = HorizontalAlignment.Center;
        medCol.AddChild(medHdr);
        medCol.AddChild(_gradeLetterLbl);
        medCol.AddChild(_gradeScoreLbl);
        _gradeMedallion.AddChild(medCol);
        topRow.AddChild(_gradeMedallion);

        root.AddChild(topRow);
        root.AddChild(S.MakeDivider());

        // 4-Bar Breakdown panel
        var barsCard = new PanelContainer();
        barsCard.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelBg, 4, 12));
        _barsBox = new VBoxContainer();
        _barsBox.AddThemeConstantOverride("separation", 8);
        barsCard.AddChild(_barsBox);
        root.AddChild(barsCard);

        // Two-column detail section
        var detailRow = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        detailRow.AddThemeConstantOverride("separation", 14);

        var objScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        var objCard = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        objCard.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelHeaderBg, 4, 12));
        _objectivesBox = new VBoxContainer();
        _objectivesBox.AddThemeConstantOverride("separation", 6);
        objCard.AddChild(_objectivesBox);
        objScroll.AddChild(objCard);
        detailRow.AddChild(objScroll);

        var ledScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        var ledCard = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        ledCard.AddThemeStyleboxOverride("panel", S.PanelBox(S.PanelBorder, S.PanelHeaderBg, 4, 12));
        _ledgerBox = new VBoxContainer();
        _ledgerBox.AddThemeConstantOverride("separation", 6);
        ledCard.AddChild(_ledgerBox);
        ledScroll.AddChild(ledCard);
        detailRow.AddChild(ledScroll);

        root.AddChild(detailRow);
        root.AddChild(S.MakeDivider());

        // Footer actions
        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 12);

        var btnReplay = S.MakeButton("OPEN AAR REPLAY (CIC / GOD VIEW)", S.Unknown, primary: true);
        btnReplay.CustomMinimumSize = new Vector2(280, 44);
        btnReplay.Pressed += OnOpenReplayPressed;
        actions.AddChild(btnReplay);

        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        actions.AddChild(spacer);

        var btnBrowser = S.MakeButton("SCENARIO BROWSER", S.Friendly);
        btnBrowser.CustomMinimumSize = new Vector2(170, 44);
        btnBrowser.Pressed += () => { Visible = false; ReturnToBrowserRequested?.Invoke(); };
        actions.AddChild(btnBrowser);

        var btnClose = S.MakeButton("CLOSE", S.TextMuted);
        btnClose.CustomMinimumSize = new Vector2(100, 44);
        btnClose.Pressed += () => { Visible = false; Closed?.Invoke(); };
        actions.AddChild(btnClose);

        root.AddChild(actions);
    }

    private void OnOpenReplayPressed()
    {
        if (TargetAarReplayBar != null && GodotObject.IsInstanceValid(TargetAarReplayBar))
        {
            if (!string.IsNullOrWhiteSpace(ReplayJsonPath) && FileAccess.FileExists(ReplayJsonPath))
                TargetAarReplayBar.LoadFile(ReplayJsonPath);
            else
                TargetAarReplayBar.LoadFromLiveRecorder();
            TargetAarReplayBar.Visible = true;
            Visible = false;
        }
        OpenAarReplayRequested?.Invoke();
    }

    private void Populate()
    {
        var rep = _report ?? new DoctrineGradeReport();
        var m = rep.Metrics ?? new DoctrineMetrics();
        var result = (_evaluator != null && _evaluator.Result != MissionResult.Pending)
            ? _evaluator.Result
            : m.MissionResult;

        _titleLbl.Text = _scenario?.Meta?.Title ?? _scenario?.Meta?.Id ?? "TACTICAL SORTIE";
        int mins = (int)(_elapsedSec / 60.0);
        int secs = (int)(_elapsedSec % 60.0);
        _elapsedLbl.Text = $"SORTIE DURATION: {mins:00}:{secs:00}   ·   DIFFICULTY: {_scenario?.Meta?.DifficultyTag ?? "TAO"}";

        Color resCol = result switch
        {
            MissionResult.Victory => S.HealthGood,
            MissionResult.Partial => S.Unknown,
            MissionResult.Defeat => S.Hostile,
            _ => S.TextMuted,
        };
        _resultLbl.Text = result.ToString().ToUpperInvariant();
        _resultLbl.AddThemeColorOverride("font_color", resCol);
        _resultBadge.AddThemeStyleboxOverride("panel",
            S.PanelBox(resCol, new Color(resCol.R * 0.18f, resCol.G * 0.18f, resCol.B * 0.18f, 0.92f), 4, 4));

        Color gradeCol = rep.Grade switch
        {
            "A" => S.HealthGood,
            "B" => S.Friendly,
            "C" => S.Unknown,
            "D" => S.HealthWarn,
            _ => S.Hostile,
        };
        _gradeLetterLbl.Text = rep.Grade;
        _gradeLetterLbl.AddThemeColorOverride("font_color", gradeCol);
        _gradeScoreLbl.Text = $"{rep.TotalScore:0.0} / 100";
        _gradeMedallion.AddThemeStyleboxOverride("panel",
            S.PanelBox(gradeCol, new Color(gradeCol.R * 0.14f, gradeCol.G * 0.14f, gradeCol.B * 0.14f, 0.95f), 6, 8));

        // 4-Bar Breakdown
        ClearBox(_barsBox);
        _barsBox.AddChild(S.MakeLabel("WAR-COLLEGE 4-PILLAR ASSESSMENT", 11, S.Friendly));
        _barsBox.AddChild(MakeScoreBar("MISSION OUTCOME", rep.MissionOutcomeScore, 40f, S.Friendly));
        _barsBox.AddChild(MakeScoreBar("ROE COMPLIANCE", rep.RoeComplianceScore, 20f, S.Unknown));
        _barsBox.AddChild(MakeScoreBar("MAGAZINE EFFICIENCY", rep.MagazineEfficiencyScore, 20f, S.RouteCyan));
        _barsBox.AddChild(MakeScoreBar("EMCON & LOGISTICS DISCIPLINE", rep.EmconAndLogisticsScore, 20f, S.HealthGood));

        // Objectives & Evaluator Notes
        ClearBox(_objectivesBox);
        _objectivesBox.AddChild(S.MakeLabel("OBJECTIVES & EVALUATOR NOTES", 11, S.Friendly));
        _objectivesBox.AddChild(S.MakeDivider());
        if (_evaluator != null && _evaluator.States.Count > 0)
        {
            foreach (var st in _evaluator.States)
            {
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 8);
                Color stCol = st.Status switch
                {
                    ObjectiveStatus.Completed => S.HealthGood,
                    ObjectiveStatus.Failed => S.Hostile,
                    _ => S.Unknown,
                };
                var badge = S.MakeLabel($"[{st.Status.ToString().ToUpperInvariant()}]", 10, stCol);
                badge.CustomMinimumSize = new Vector2(88, 0);
                var text = S.MakeLabel($"{st.Spec.Description} — {st.StatusDetail}", 12, S.TextPrimary);
                text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                row.AddChild(badge);
                row.AddChild(text);
                _objectivesBox.AddChild(row);
            }
        }
        else
        {
            _objectivesBox.AddChild(S.MakeLabel($"Objectives Completed: {m.ObjectivesCompleted} / {m.ObjectivesTotal}", 12, S.TextPrimary));
        }

        if (rep.SummaryNotes != null && rep.SummaryNotes.Count > 0)
        {
            _objectivesBox.AddChild(S.MakeDivider());
            _objectivesBox.AddChild(S.MakeLabel("DOCTRINE NOTES", 10, S.Unknown));
            foreach (string note in rep.SummaryNotes)
            {
                var nl = S.MakeLabel($"•  {note}", 11, S.TextMuted);
                nl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                _objectivesBox.AddChild(nl);
            }
        }

        // Casualty & Expenditure Ledger
        ClearBox(_ledgerBox);
        _ledgerBox.AddChild(S.MakeLabel("CASUALTY & EXPENDITURE LEDGER", 11, S.Unknown));
        _ledgerBox.AddChild(S.MakeDivider());
        AddKv(_ledgerBox, "Blue Forces Lost", $"{m.BlueUnitsLost} / {m.BlueUnitsInitial}", m.BlueUnitsLost > 0 ? S.Hostile : S.HealthGood);
        AddKv(_ledgerBox, "CLF Logistics Ships Lost", $"{m.ClfLost} / {m.ClfInitial}", m.ClfLost > 0 ? S.Hostile : S.HealthGood);
        AddKv(_ledgerBox, "Hostile Threats Neutralized", m.ThreatsNeutralized.ToString(), S.Friendly);
        AddKv(_ledgerBox, "SM-6 Interceptors Expended", m.Sm6Expended.ToString(), S.TextPrimary);
        AddKv(_ledgerBox, "NSM / Cruise Missiles Expended", m.NsmExpended.ToString(), S.TextPrimary);
        AddKv(_ledgerBox, "Magazine Exchange Ratio", $"{m.ExchangeRatio:0.00} threats / round", S.RouteCyan);
        _ledgerBox.AddChild(S.MakeDivider());
        AddKv(_ledgerBox, "Neutral Shipping Casualties", m.NeutralCasualties.ToString(), m.NeutralCasualties > 0 ? S.Hostile : S.HealthGood);
        AddKv(_ledgerBox, "Neutral ROE Violations", m.ShotsAtNeutral.ToString(), m.ShotsAtNeutral > 0 ? S.Hostile : S.HealthGood);
        AddKv(_ledgerBox, "Unverified Unknown Fires", m.ShotsAtUnverifiedUnknownUnderTight.ToString(), m.ShotsAtUnverifiedUnknownUnderTight > 0 ? S.HealthWarn : S.HealthGood);
        AddKv(_ledgerBox, "SATVUL Emission Exposures",
            m.SatvulEnabled ? $"{m.SatvulEmissionViolations} / {m.SatvulPassSamples} passes" : "SATVUL OFF",
            m.SatvulEmissionViolations > 0 ? S.HealthWarn : S.HealthGood);
        _ledgerBox.AddChild(S.MakeDivider());
        var pestoRules = PestoRules.Load();
        if (!pestoRules.Enabled)
        {
            AddKv(_ledgerBox, "Fleet PESTO Readiness", "PESTO DISABLED", PestoUiStyle.RatingNa);
        }
        else
        {
            var blueAlive = Ship.All.Where(s => s != null && IsInstanceValid(s) && !s.Sunk && s.Side == 0).ToList();
            int c1 = 0, c2 = 0, c3 = 0, c4 = 0, openCas = 0;
            foreach (var sh in blueAlive)
            {
                var st = sh.EnsureReadiness();
                st.RefreshFromShip(sh, pestoRules);
                switch (st.OverallRating)
                {
                    case ReadinessRating.C1: c1++; break;
                    case ReadinessRating.C2: c2++; break;
                    case ReadinessRating.C3: c3++; break;
                    case ReadinessRating.C4: c4++; break;
                }
                openCas += st.OpenCasrepCount;
            }
            AddKv(_ledgerBox, "Blue Fleet Readiness (C1/C2/C3/C4)", $"{c1} / {c2} / {c3} / {c4}", c4 > 0 ? PestoUiStyle.RatingC4 : c3 > 0 ? PestoUiStyle.RatingC3 : PestoUiStyle.RatingC1);
            AddKv(_ledgerBox, "Open Blue CASREPs at Debrief", openCas.ToString(), openCas > 0 ? PestoUiStyle.RatingC3 : PestoUiStyle.RatingC1);
        }
    }

    private static HBoxContainer MakeScoreBar(string title, float score, float max, Color accent)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);

        var nameLbl = S.MakeLabel(title, 11, S.TextPrimary);
        nameLbl.CustomMinimumSize = new Vector2(220, 0);
        row.AddChild(nameLbl);

        var bar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = max,
            Value = Mathf.Clamp(score, 0f, max),
            ShowPercentage = false,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 18),
        };
        bar.AddThemeStyleboxOverride("background", S.PanelBox(S.PanelBorder, S.PanelBgDeep, 3, 0));
        bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat
        {
            BgColor = new Color(accent.R, accent.G, accent.B, 0.85f),
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3,
        });
        row.AddChild(bar);

        var valLbl = S.MakeLabel($"{score:0.0} / {max:0}", 12, accent);
        valLbl.CustomMinimumSize = new Vector2(86, 0);
        valLbl.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(valLbl);

        return row;
    }

    private static void AddKv(VBoxContainer parent, string key, string value, Color valueColor)
    {
        var row = S.MakeKvRow(key, out var valLbl, valueColor);
        valLbl.Text = value;
        parent.AddChild(row);
    }

    private static void ClearBox(VBoxContainer box)
    {
        if (box == null) return;
        foreach (Node ch in box.GetChildren())
            ch.QueueFree();
    }
}
