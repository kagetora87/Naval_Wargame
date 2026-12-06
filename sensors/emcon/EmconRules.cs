using System.Text;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.Weapons.Doctrine;

namespace NavalWargame.Sensors.Emcon;

/// <summary>
/// Standing Emission Control (EMCON) posture from least restrictive (<see cref="Delta"/>)
/// to full electronic silence (<see cref="Alpha"/>).
/// </summary>
public enum EmconState
{
    /// <summary>Unrestricted: all fitted radars, active sonar, jammers, and Link 16 allowed.</summary>
    Delta = 0,
    /// <summary>Intermittent / Controlled: search radars blink on a duty cycle; active sonar off; jammers reactive-only; Link 16 allowed.</summary>
    Charlie = 1,
    /// <summary>Passive + Comms: all radars, active sonar, and jammers silenced; Link 16 and passive sensors allowed.</summary>
    Bravo = 2,
    /// <summary>Full Electronic Silence: all radars, active sonar, jammers, and Link 16 silenced; passive sensors only.</summary>
    Alpha = 3,
}

/// <summary>
/// Standing EMCON rules, Charlie blink cycle defaults, and emitter RF defaults.
/// File: `res://sensors/emcon/emcon_rules.tres` (live-editable on the F1 Tuning screen).
/// </summary>
[GlobalClass]
public partial class EmconRules : Resource, IReadout
{
    public const string Path = "res://sensors/emcon/emcon_rules.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "EMCON · Emission control";
    /// <summary>Master switch for standing EMCON enforcement (off: standing EMCON imposes no silence).</summary>
    [Export] public bool Enabled = true;
    /// <summary>Default standing EMCON state for newly created units (Delta = unrestricted).</summary>
    [Export] public EmconState DefaultState = EmconState.Delta;

    [ExportGroup("Charlie blink cycle")]
    /// <summary>Seconds a search radar radiates during each EMCON Charlie blink-on window (s). Placeholder.</summary>
    [Export(PropertyHint.Range, "1,120,0.5")] public float DefaultBlinkOnSeconds = 6f;
    /// <summary>Seconds a search radar stays silent during each EMCON Charlie blink-off window (s). Placeholder.</summary>
    [Export(PropertyHint.Range, "1,300,0.5")] public float DefaultBlinkOffSeconds = 18f;
    /// <summary>Allow fire-control radars (e.g. SPG/FC) to radiate continuously in EMCON Charlie while search radars blink.</summary>
    [Export] public bool AllowFireControlInCharlie = true;
    /// <summary>Allow reactive unit doctrine (incoming threat AECM trigger) to override EMCON Charlie jammer silence.</summary>
    [Export] public bool AllowReactiveJammerInCharlie = true;
    /// <summary>Allow active sonar transmissions in EMCON Charlie (off by default: active sonar silent in Charlie).</summary>
    [Export] public bool AllowActiveSonarInCharlie = false;

    [ExportGroup("Emitter defaults")]
    /// <summary>Estimated radiated power (kW) of a reference-strength shipboard jammer in the emitter registry. Placeholder.</summary>
    [Export] public float DefaultJammerPowerKw = 10f;
    /// <summary>Antenna gain (dB) of shipboard jammers in the emitter registry. Placeholder.</summary>
    [Export] public float DefaultJammerGainDb = 12f;
    /// <summary>Estimated radiated power (kW) of active radar missile seekers in the emitter registry. Placeholder.</summary>
    [Export] public float DefaultSeekerPowerKw = 15f;
    /// <summary>Antenna gain (dB) of active radar missile seekers in the emitter registry. Placeholder.</summary>
    [Export] public float DefaultSeekerGainDb = 22f;
    /// <summary>Estimated radiated power (kW) of Link 16 datalink terminals in the emitter registry. Placeholder.</summary>
    [Export] public float DefaultDatalinkPowerKw = 1f;
    /// <summary>Antenna gain (dB) of Link 16 datalink antennas in the emitter registry. Placeholder.</summary>
    [Export] public float DefaultDatalinkGainDb = 3f;

    private static EmconRules _loaded;
    private static EmconRules _override;
    public static bool HasOverride => _override != null;
    public static void SetOverride(EmconRules rules) => _override = rules;

    public static EmconRules Load()
    {
        if (_override != null) return _override;
        if (_loaded != null) return _loaded;
        _loaded = ResourceLoader.Exists(Path) ? ResourceLoader.Load(Path) as EmconRules : null;
        return _loaded ??= new EmconRules();
    }

    /// <summary>True when a radar set is classified as a fire-control radar (FC / SPG).</summary>
    public static bool IsFireControlRadar(RadarSettings set)
    {
        string sn = set?.ShortName;
        if (string.IsNullOrEmpty(sn)) return false;
        return sn.Contains("fc", System.StringComparison.OrdinalIgnoreCase)
            || sn.Contains("spg", System.StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Maps a reactive ARH missile defense policy onto its minimum equivalent <see cref="EmconState"/>.</summary>
    public static EmconState FromReactivePolicy(ArhEmconPolicy policy) => policy switch
    {
        ArhEmconPolicy.SilenceSearchRadars => EmconState.Charlie,
        ArhEmconPolicy.FullRadarSilence => EmconState.Bravo,
        _ => EmconState.Delta,
    };

    /// <summary>Returns the stricter of a standing <see cref="EmconState"/> and a reactive <see cref="ArhEmconPolicy"/>.</summary>
    public static EmconState MergeState(EmconState standing, ArhEmconPolicy reactive) =>
        (EmconState)Mathf.Max((int)standing, (int)FromReactivePolicy(reactive));

    /// <summary>
    /// Evaluates whether a periodic blink cycle is in its radiating window at elapsed <paramref name="cycleTimeSec"/>.
    /// Period = onSeconds + offSeconds; [0, onSeconds) is ON, [onSeconds, period) is OFF.
    /// </summary>
    public static bool IsBlinkWindowOn(double cycleTimeSec, float onSeconds, float offSeconds)
    {
        if (offSeconds <= 0f) return true;
        if (onSeconds <= 0f) return false;
        double period = onSeconds + offSeconds;
        double phase = cycleTimeSec % period;
        if (phase < 0.0) phase += period;
        return phase < onSeconds;
    }

    /// <summary>Horizontal compass bearing (deg, 0 = North/-Z, clockwise) from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static float BearingDeg(Vector3 from, Vector3 to)
    {
        float dx = to.X - from.X;
        float dz = to.Z - from.Z;
        if (dx * dx + dz * dz < 1e-8f) return 0f;
        return Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(dx, -dz)), 360f);
    }

    /// <summary>
    /// True when <paramref name="halfWidthDeg"/> &gt; 0 and <paramref name="bearingDeg"/> lies inside
    /// [<paramref name="centerDeg"/> - halfWidthDeg, <paramref name="centerDeg"/> + halfWidthDeg] wrapped 0..360.
    /// </summary>
    public static bool IsBearingInSector(float bearingDeg, float centerDeg, float halfWidthDeg)
    {
        if (halfWidthDeg <= 0f) return false;
        if (halfWidthDeg >= 180f) return true;
        float diff = Mathf.Abs(Mathf.PosMod(bearingDeg - centerDeg + 180f, 360f) - 180f);
        return diff <= halfWidthDeg + 1e-4f;
    }

    /// <summary>True when a radar is allowed to transmit given standing EMCON, reactive ARH policy, radar role, and blink phase.</summary>
    public bool AllowsRadar(EmconState standing, ArhEmconPolicy reactive, bool isFireControl, bool blinkWindowOn)
    {
        if (!Enabled)
            return reactive == ArhEmconPolicy.None || (reactive == ArhEmconPolicy.SilenceSearchRadars && isFireControl);

        EmconState eff = MergeState(standing, reactive);
        if (eff >= EmconState.Bravo) return false;
        if (reactive == ArhEmconPolicy.SilenceSearchRadars && !isFireControl) return false;
        if (eff == EmconState.Charlie)
            return isFireControl ? AllowFireControlInCharlie : blinkWindowOn;
        return true;
    }

    /// <summary>True when active sonar transmissions are allowed under <paramref name="standing"/> EMCON.</summary>
    public bool AllowsActiveSonar(EmconState standing)
    {
        if (!Enabled) return true;
        return standing switch
        {
            EmconState.Delta => true,
            EmconState.Charlie => AllowActiveSonarInCharlie,
            _ => false,
        };
    }

    /// <summary>True when electronic jamming is allowed under <paramref name="standing"/> EMCON.</summary>
    public bool AllowsJammer(EmconState standing, bool reactiveDoctrineOverride)
    {
        if (!Enabled) return true;
        return standing switch
        {
            EmconState.Delta => true,
            EmconState.Charlie => AllowReactiveJammerInCharlie && reactiveDoctrineOverride,
            _ => false,
        };
    }

    /// <summary>True when Link 16 transmissions are allowed under <paramref name="standing"/> EMCON.</summary>
    public bool AllowsLink16(EmconState standing)
    {
        if (!Enabled) return true;
        return standing != EmconState.Alpha;
    }

    public string Readout()
    {
        var sb = new StringBuilder();
        float period = DefaultBlinkOnSeconds + DefaultBlinkOffSeconds;
        float duty = period > 0.01f ? DefaultBlinkOnSeconds / period * 100f : 100f;
        sb.Append($"EMCON enforcement: {(Enabled ? "ACTIVE" : "OFF")} · Default state: {DefaultState}.\n");
        sb.Append($"Charlie blink default: {DefaultBlinkOnSeconds:0.#} s ON / {DefaultBlinkOffSeconds:0.#} s OFF ({duty:0.#}% duty, {period:0.#} s period).\n");
        sb.Append("State matrix (Search / FC / Sonar Act / Jammer / Link-16):\n");
        sb.Append("  Delta  : ON / ON / ON / ON / ON\n");
        sb.Append($"  Charlie: BLINK / {(AllowFireControlInCharlie ? "ON" : "OFF")} / {(AllowActiveSonarInCharlie ? "ON" : "OFF")} / {(AllowReactiveJammerInCharlie ? "REACTIVE" : "OFF")} / ON\n");
        sb.Append("  Bravo  : OFF / OFF / OFF / OFF / ON\n");
        sb.Append("  Alpha  : OFF / OFF / OFF / OFF / OFF\n");

        var active = EmitterRegistry.Active();
        int search = 0, fc = 0, jam = 0, seeker = 0, link = 0;
        for (int i = 0; i < active.Count; i++)
        {
            switch (active[i].Band)
            {
                case EmitterBand.SearchRadar: search++; break;
                case EmitterBand.FireControlRadar: fc++; break;
                case EmitterBand.Jammer: jam++; break;
                case EmitterBand.ActiveSeeker: seeker++; break;
                case EmitterBand.Datalink: link++; break;
            }
        }
        sb.Append($"\nActive emitters ({active.Count}): {search} search, {fc} fire-control, {jam} jammer, {seeker} active seeker, {link} datalink.\n");
        if (EmconController.All.Count > 0)
        {
            int restricted = 0;
            for (int i = 0; i < EmconController.All.Count; i++)
                if (EmconController.All[i].EffectiveState != EmconState.Delta) restricted++;
            sb.Append($"Controlled units: {EmconController.All.Count} ({restricted} restricted).");
        }
        return sb.ToString().TrimEnd();
    }
}
