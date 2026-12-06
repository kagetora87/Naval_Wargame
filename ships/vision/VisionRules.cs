using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Ships.Vision;

/// <summary>
/// Fog of war, as in other strategy games: the player always sees the terrain and their own ships; ships of other sides
/// are drawn only while one of the player's ships has vision on them, and fade in and out. Who sees whom comes from each
/// ship class's vision file (<see cref="VisionSettings"/>), the horizon, the land in between and the environment.
/// File: `res://ships/vision/vision_rules.tres` (Tuning screen, F1). Every value is a neutral placeholder.
/// </summary>
[GlobalClass]
public partial class VisionRules : Resource, IReadout
{
    public const string Path = "res://ships/vision/vision_rules.tres";
    /// <summary>Side index reserved for neutral civilian shipping and air traffic (Side 0 = Player/Blue, 1 = OpFor/Red, 2 = Neutral/White).</summary>
    public const int NeutralSide = 2;

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Fog of war";
    /// <summary>Turns fog of war on or off (off: every ship is always drawn).</summary>
    [Export] public bool Enabled = true;
    /// <summary>The side the player commands. Ships of this side are always drawn and give the player vision.</summary>
    [Export(PropertyHint.Range, "0,7,1")] public int PlayerSide;
    /// <summary>Draw every ship whatever the player's ships see (for looking at a battle while building it). Vision is still
    /// worked out.</summary>
    [Export] public bool RevealAll;
    /// <summary>Seconds between vision checks for each ship (game time). Placeholder.</summary>
    [Export(PropertyHint.Range, "0.05,5,0.05")] public float CheckInterval = 0.5f;

    [ExportGroup("Fading")]
    /// <summary>Seconds a ship takes to fade in once it is seen. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,10,0.1")] public float FadeInTime = 1.5f;
    /// <summary>Seconds a ship stays fully drawn after vision on it is lost. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,60,0.5")] public float HoldTime = 2f;
    /// <summary>Seconds a ship takes to fade out after that. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,30,0.1")] public float FadeOutTime = 4f;

    [ExportGroup("Horizon")]
    /// <summary>The curve of the sea hides ships beyond the horizon of the observer's and the target's heights.</summary>
    [Export] public bool UseHorizon = true;
    /// <summary>Horizon distance for eyes and cameras, as a multiple of the plain geometric horizon (x): 3.57 km for each
    /// square-root metre of height. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.5,2,0.01")] public float VisualHorizonFactor = 1f;
    /// <summary>Horizon distance for radar, as a multiple of the geometric horizon (x); radar bends a little over the
    /// curve. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.5,2,0.01")] public float RadarHorizonFactor = 1.15f;

    [ExportGroup("Land")]
    /// <summary>Land between two ships blocks vision.</summary>
    [Export] public bool LandBlocks = true;
    /// <summary>Distance between the points checked along the line of sight (m). Placeholder.</summary>
    [Export(PropertyHint.Range, "20,1000,10")] public float LandCheckSpacing = 150f;

    private static VisionRules _loaded;

    public static VisionRules Load()
    {
        if (_loaded != null) return _loaded;
        _loaded = ResourceLoader.Exists(Path) ? ResourceLoader.Load(Path) as VisionRules : null;
        return _loaded ??= new VisionRules();
    }

    /// <summary>Distance (m) at which the sea's curve hides a target of this height (m) from an observer at this height (m).</summary>
    public float Horizon(float observerHeight, float targetHeight, SightBy by)
    {
        if (!UseHorizon) return float.MaxValue;
        float f = by == SightBy.Radar ? RadarHorizonFactor : VisualHorizonFactor;
        return 3570f * f * (Mathf.Sqrt(Mathf.Max(observerHeight, 0f)) + Mathf.Sqrt(Mathf.Max(targetHeight, 0f)));
    }

    public string Readout()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append($"Fog of war is {(Enabled ? "on" : "off")}{(RevealAll ? ", every ship drawn (reveal all)" : "")}; the player is side {PlayerSide}.\n");
        sb.Append($"A sighted ship fades in over {FadeInTime:0.#} s; a lost one stays {HoldTime:0.#} s, then fades out over {FadeOutTime:0.#} s.\n");
        sb.Append("\nHorizon in km, eyes / radar, to a target 2 m, 15 m and 30 m tall:\n");
        foreach (float oh in new[] { 5f, 15f, 30f })
        {
            sb.Append($"  from {oh:0} m up:");
            foreach (float th in new[] { 2f, 15f, 30f })
                sb.Append($"   {Km(Horizon(oh, th, SightBy.Lookout))} / {Km(Horizon(oh, th, SightBy.Radar))}");
            sb.Append('\n');
        }
        sb.Append("\nRight now (weather, light, sea state, jamming not counted), who sees whom at what range:\n");
        var all = new System.Collections.Generic.List<VisionSettings>(VisionSettings.All());
        foreach (var o in all)
            foreach (var t in all)
            {
                float r = Sight.BestRange(this, o, t, out SightBy by);
                sb.Append($"  {o.ClassName} sees {t.ClassName}: {(by == SightBy.None ? "never" : $"{Km(r)} km by {Sight.Word(by)}")}\n");
            }
        var live = ShipVision.All;
        if (live.Count > 0)
        {
            sb.Append("\nShips in this battle:\n");
            foreach (var v in live)
                if (GodotObject.IsInstanceValid(v) && v.Ship != null)
                    sb.Append($"  {v.Ship.Name} (side {v.Ship.Side}): {(v.Ship.Side == PlayerSide ? "own" : v.SeenNow ? $"seen by {v.SeenFrom?.Name} ({Sight.Word(v.SeenBy)})" : "not seen")}, drawn {v.Shown:0.00}\n");
        }
        return sb.ToString().TrimEnd();
    }

    internal static string Km(float m) => m >= float.MaxValue * 0.5f ? "no limit" : (m / 1000f).ToString("0.#");
}
