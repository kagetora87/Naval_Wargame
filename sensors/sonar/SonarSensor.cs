using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;

namespace NavalWargame.Sensors.Sonar;

/// <summary>
/// Sonar receiver/emitter attached to a submarine or ASW surface ship.
/// Evaluates passive &amp; active sonar equations against all <see cref="SonarEcho.All"/> contacts
/// and reports detections directly into <see cref="TrackFiles"/> so HUD, Link 16, and weapons use them seamlessly.
/// </summary>
public partial class SonarSensor : Node
{
    public Ship OwnerShip;
    public string SettingsPath = "res://sensors/sonar/sets/virginia_bqq10.tres";
    public bool PassiveEnabled = true;
    public bool ActiveEnabled = false;
    public int Scans { get; private set; }
    public int LastContacts { get; private set; }

    private SonarSettings _settings;
    private string _loadedPath;
    private float _timer;
    private readonly RandomNumberGenerator _rng = new();

    public SonarSettings Settings
    {
        get
        {
            if (SettingsPath != _loadedPath)
            {
                _loadedPath = SettingsPath;
                _settings = !string.IsNullOrEmpty(SettingsPath) && ResourceLoader.Exists(SettingsPath)
                    ? ResourceLoader.Load<SonarSettings>(SettingsPath)
                    : new SonarSettings();
            }
            return _settings;
        }
    }

    public override void _Ready()
    {
        _rng.Randomize();
        _timer = _rng.RandfRange(0.2f, 1.2f);
    }

    public override void _Process(double delta)
    {
        if (OwnerShip == null || !IsInstanceValid(OwnerShip) || OwnerShip.Sunk) return;

        // Propagate active-pinging state onto owner's SonarEcho for realistic counter-detection!
        var ownEcho = OwnerShip.GetNodeOrNull<SonarEcho>("SonarEcho");
        if (ownEcho != null) ownEcho.ActivePinging = ActiveEnabled && Settings.HasActive;

        if (!PassiveEnabled && !ActiveEnabled) return;
        _timer -= (float)delta;
        if (_timer > 0f) return;

        var s = Settings;
        _timer = Mathf.Max(s.ScanPeriod, 0.5f);
        Scans++;
        ScanOnce(s);
    }

    public void ScanOnce(SonarSettings s = null)
    {
        s ??= Settings;
        if (OwnerShip == null || !IsInstanceValid(OwnerShip) || OwnerShip.Sunk) return;
        var rules = SonarRules.Load();
        float ownDepth = OwnerShip is Submarine ownSub ? ownSub.CurrentDepthMeters : 5f;
        float ownKn = OwnerShip.Speed / 0.514444f;
        Vector3 ownPos = OwnerShip.GlobalPosition;
        Vector3 ownFwd = OwnerShip.Forward;
        int hits = 0;

        foreach (var echo in SonarEcho.All)
        {
            if (echo == null || !IsInstanceValid(echo) || echo.Body == null || !IsInstanceValid(echo.Body)) continue;
            if (echo.Body == OwnerShip || echo.Body.Sunk || echo.Body.Side == OwnerShip.Side) continue;

            var res = SonarModel.Evaluate(
                ownPos, ownDepth, ownFwd, ownKn, ActiveEnabled, s,
                echo.Body.GlobalPosition, echo.DepthMeters, echo.Body.Forward,
                echo.RadiatedNoiseDb(rules), echo.BaseTargetStrengthDb, echo.ActivePinging,
                rules);

            if (!res.Detected) continue;
            hits++;

            // Report into TrackFiles via the target's RadarEcho node (every Ship & Submarine has one)
            var rEcho = echo.Body.GetNodeOrNull<RadarEcho>("RadarEcho");
            if (rEcho == null) continue;

            // Passive sonar has larger range uncertainty than active ping
            float posErr = res.ActiveHit
                ? Mathf.Clamp(res.RangeMeters * 0.015f, 15f, 220f)
                : Mathf.Clamp(res.RangeMeters * Mathf.DegToRad(res.BearingErrorDeg) * 0.65f, 40f, 1400f);
            float ang = _rng.Randf() * Mathf.Tau;
            Vector3 reportedPos = echo.Body.GlobalPosition + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * (posErr * 0.35f);

            var ret = new RadarReturn
            {
                Db = Mathf.Clamp(res.SignalExcessDb + 8f, 4f, 40f),
                Range = res.RangeMeters,
                CrossSection = echo.IsSubmarine ? 180f : 600f,
                Blocked = "",
            };
            string tag = res.ActiveHit ? $"{s.ShortName} ACT" : res.CounterDetected ? $"{s.ShortName} INT" : $"{s.ShortName} PAS";
            TrackFiles.Report(OwnerShip.Side, rEcho, ret, reportedPos, posErr, tag, OwnerShip);
        }
        LastContacts = hits;
    }
}
