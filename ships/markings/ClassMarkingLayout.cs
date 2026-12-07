using Godot;

namespace NavalWargame.Ships.Markings;

/// <summary>What a painted spot shows.</summary>
public enum MarkKind { HullNumber, Name }

/// <summary>
/// Where one ship class carries its painted hull number and name. File per class:
/// res://ships/markings/classes/&lt;class&gt;_markings.tres, where &lt;class&gt; is the model's folder name
/// (assets/ships/ddg51/ddg51.gltf -> ddg51). Positions are in the model's own frame: station metres
/// forward of the model origin (midships), heights above the waterline, lateral metres to starboard.
/// The game finds the hull surface itself by casting a ray at the target meshes, so the numbers
/// below only say where on the hull, not how far out the plating is.
/// </summary>
[GlobalClass]
public partial class ClassMarkingLayout : Resource
{
    [Export] public string DisplayName = "Markings layout";
    /// <summary>Mesh node names the marks are painted on (the hull plating); nothing else receives them.</summary>
    [Export] public string[] TargetMeshes = { "Hull" };
    /// <summary>Marks fade out beyond this camera distance (m).</summary>
    [Export] public float FadeDistance = 1400f;
    /// <summary>Texture resolution of the marks (pixels per metre of character height).</summary>
    [Export] public float PixelsPerMetre = 90f;
    /// <summary>Depth of the projection box either side of the hull surface (m).</summary>
    [Export] public float ProjectionDepth = 0.8f;

    [ExportGroup("Bow (both sides)")]
    [Export] public bool BowEnabled = true;
    [Export] public MarkKind BowKind = MarkKind.HullNumber;
    /// <summary>Centre of the mark, metres forward of midships (m).</summary>
    [Export] public float BowStation = 60f;
    /// <summary>Centre of the mark above the waterline (m).</summary>
    [Export] public float BowHeight = 7.9f;
    /// <summary>Character height (m).</summary>
    [Export] public float BowCharHeight = 2.4f;
    /// <summary>Widest the mark may be; long text is squeezed to fit (m).</summary>
    [Export] public float BowMaxWidth = 5.8f;
    [Export] public MarkScheme BowScheme = MarkScheme.Main;

    [ExportGroup("Quarter (both sides)")]
    [Export] public bool QuarterEnabled;
    [Export] public MarkKind QuarterKind = MarkKind.HullNumber;
    /// <summary>Centre of the mark, metres forward of midships; negative is aft (m).</summary>
    [Export] public float QuarterStation = -74f;
    /// <summary>Centre of the mark above the waterline (m).</summary>
    [Export] public float QuarterHeight = 5f;
    /// <summary>Character height (m).</summary>
    [Export] public float QuarterCharHeight = 0.9f;
    /// <summary>Widest the mark may be (m).</summary>
    [Export] public float QuarterMaxWidth = 2.2f;
    [Export] public MarkScheme QuarterScheme = MarkScheme.LowVisLight;

    [ExportGroup("Transom")]
    [Export] public bool TransomEnabled;
    [Export] public MarkKind TransomKind = MarkKind.Name;
    /// <summary>Centre of the mark above the waterline (m).</summary>
    [Export] public float TransomHeight = 3.3f;
    /// <summary>Centre of the mark to starboard of the centreline; negative is to port (m).</summary>
    [Export] public float TransomLateral = -0.5f;
    /// <summary>Character height (m).</summary>
    [Export] public float TransomCharHeight = 0.55f;
    /// <summary>Widest the mark may be (m).</summary>
    [Export] public float TransomMaxWidth = 5f;
    [Export] public MarkScheme TransomScheme = MarkScheme.NameDark;

    [ExportGroup("Flight deck (reads from astern)")]
    [Export] public bool DeckEnabled;
    [Export] public MarkKind DeckKind = MarkKind.HullNumber;
    /// <summary>Centre of the mark, metres forward of midships; negative is aft (m).</summary>
    [Export] public float DeckStation = -69f;
    /// <summary>Centre of the mark to starboard of the centreline; negative is to port (m).</summary>
    [Export] public float DeckLateral;
    /// <summary>Character height, measured fore and aft (m).</summary>
    [Export] public float DeckCharHeight = 2f;
    /// <summary>Widest the mark may be (m).</summary>
    [Export] public float DeckMaxWidth = 4.5f;
    [Export] public MarkScheme DeckScheme = MarkScheme.LowVisLight;

    [ExportGroup("Superstructure (port face)")]
    /// <summary>A big numeral on the port face of an island or deckhouse (LHA/LHD/CV style). The mark lands on
    /// the first target mesh a ray from port meets at this station and height, so list the island mesh in
    /// TargetMeshes.</summary>
    [Export] public bool IslandEnabled;
    [Export] public MarkKind IslandKind = MarkKind.HullNumber;
    /// <summary>Centre of the mark, metres forward of midships; negative is aft (m).</summary>
    [Export] public float IslandStation;
    /// <summary>Centre of the mark above the waterline (m).</summary>
    [Export] public float IslandHeight = 24f;
    /// <summary>Character height (m).</summary>
    [Export] public float IslandCharHeight = 6f;
    /// <summary>Widest the mark may be (m).</summary>
    [Export] public float IslandMaxWidth = 5f;
    [Export] public MarkScheme IslandScheme = MarkScheme.Main;

    public static string PathFor(string classId) => $"res://ships/markings/classes/{classId}_markings.tres";

    private static readonly System.Collections.Generic.Dictionary<string, ClassMarkingLayout> _loaded = new();

    /// <summary>Shared instance per class (kept alive, so Tuning screen edits stay live).</summary>
    public static ClassMarkingLayout Load(string classId)
    {
        if (string.IsNullOrEmpty(classId)) return null;
        if (_loaded.TryGetValue(classId, out var l) && (l == null || IsInstanceValid(l))) return l;
        string p = PathFor(classId);
        l = ResourceLoader.Exists(p) ? GD.Load<ClassMarkingLayout>(p) : null;
        _loaded[classId] = l;
        return l;
    }
}
