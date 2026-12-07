using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using NavalWargame.World.Scenarios;

namespace NavalWargame.World.Editor;

/// <summary>
/// JSON-friendly 2D terrain-plane coordinate DTO where <see cref="X"/> is world X and
/// <see cref="Y"/> is world Z (matching <see cref="TerrainGenerator.Site.Pos"/> and <see cref="TerrainWorld.HeightAt"/>).
/// </summary>
public struct Vec2Spec
{
    public float X;
    public float Y;

    public Vec2Spec(float x, float y)
    {
        X = x;
        Y = y;
    }

    public Vector2 ToVector2() => new(X, Y);
    public static Vec2Spec FromVector2(Vector2 v) => new(v.X, v.Y);
    public static implicit operator Vector2(Vec2Spec v) => v.ToVector2();
    public static implicit operator Vec2Spec(Vector2 v) => FromVector2(v);
}

/// <summary>
/// Non-destructive terrain flattening pad override applied over the seeded base heightmap
/// by <see cref="TerrainGrader"/> with a C1 cosine embankment blend.
/// </summary>
public sealed class PadGrade
{
    public string Id = "";
    public Vec2Spec Center;
    public Vec2Spec HalfExtents = new(16f, 16f);
    public float TargetHeight;
    public float BlendRadius = 24f;
    public float YawDeg;

    public PadGrade Clone() => new()
    {
        Id = Id,
        Center = Center,
        HalfExtents = HalfExtents,
        TargetHeight = TargetHeight,
        BlendRadius = BlendRadius,
        YawDeg = YawDeg,
    };
}

/// <summary>Hand-placed infrastructure or maritime building entry inside an <see cref="IslandLayoutDefinition"/>.</summary>
public sealed class PlacedBuildingSpec
{
    public string Id = "";
    public string AssetPath = "";
    public Vec3Spec Position;
    public float YawDeg;
    public Vec3Spec Scale = new(1f, 1f, 1f);
    public SiteRole? SiteRole;
    public int Side = -1;
    public string SiteName = "";
    /// <summary>Optional explicit <see cref="NavalWargame.Aircraft.Airbase.AirfieldGeometry.Id"/> this hangar is bound to (empty = auto-bind nearest runway within max taxi distance).</summary>
    public string BoundRunwayId = "";
    public string PadGradeId = "";
    public int Landmass = -1;
    public bool LockExplicitY;

    public SiteRole EffectiveSiteRole(IslandAssetCatalog.Entry entry = null) =>
        SiteRole ?? (entry ?? IslandAssetCatalog.Resolve(AssetPath)).DefaultSiteRole;

    public PlacedBuildingSpec Clone() => new()
    {
        Id = Id,
        AssetPath = AssetPath,
        Position = Position,
        YawDeg = YawDeg,
        Scale = Scale,
        SiteRole = SiteRole,
        Side = Side,
        SiteName = SiteName,
        PadGradeId = PadGradeId,
        Landmass = Landmass,
        LockExplicitY = LockExplicitY,
    };
}

/// <summary>Drag-to-build modular infrastructure network categories (Phase 2).</summary>
public enum NetworkKind
{
    AsphaltRoad,
    DirtRoad,
    PowerLine,
    PerimeterFence,
    PierQuay,
    Breakwater,
    Runway,
    Taxiway,
    IslandRoad,
}

/// <summary>Polyline specification for drag-to-build modular networks (roads, power, fences, piers, breakwaters, runways).</summary>
public sealed class NetworkPolylineSpec
{
    public string Id = "";
    public NetworkKind Kind = NetworkKind.AsphaltRoad;
    public List<Vec3Spec> Points = new();
    public bool Closed;
    public bool UseHvTowers;
    public bool IsQuay;
    public bool NoEndcap;
    public bool Flipped;
    public bool WiresOnly;
    public int Side = -1;
    public string SiteName = "";
    /// <summary>Optional explicit <see cref="NavalWargame.Aircraft.Airbase.AirfieldGeometry.Id"/> this hangar is bound to (empty = auto-bind nearest runway within max taxi distance).</summary>
    public string BoundRunwayId = "";

    public NetworkPolylineSpec Clone() => new()
    {
        Id = Id,
        Kind = Kind,
        Points = new List<Vec3Spec>(Points),
        Closed = Closed,
        UseHvTowers = UseHvTowers,
        IsQuay = IsQuay,
        NoEndcap = NoEndcap,
        Flipped = Flipped,
        WiresOnly = WiresOnly,
        Side = Side,
        SiteName = SiteName,
    };
}

/// <summary>Schema placeholder for compound prefab stamp placements (implemented in Phase 3).</summary>
public sealed class StampPlacementSpec
{
    public string Id = "";
    public string StampName = "";
    public Vec3Spec Position;
    public float YawDeg;

    public StampPlacementSpec Clone() => new()
    {
        Id = Id,
        StampName = StampName,
        Position = Position,
        YawDeg = YawDeg,
    };
}

/// <summary>
/// Portable JSON override layered on top of a procedural <see cref="BaseMapSeed"/> island map
/// without mutating base seed heightmap caches.
/// </summary>
public enum SurfacePadKind
{
    ConcreteApron,
    BaseTarmac,
    CompactedGravel,
    HardpackDirt,
}

/// <summary>Player-placed ground surface foundation pad rendered on a unified 4 m tile grid.</summary>
public sealed class SurfacePadSpec
{
    public string Id = "";
    public SurfacePadKind Kind = SurfacePadKind.ConcreteApron;
    public Vec2Spec Center;
    public Vec2Spec HalfExtents = new(12f, 12f);
    public float YawDeg;
    public float TargetHeight;
    public string PadGradeId = "";

    public SurfacePadSpec Clone() => new()
    {
        Id = Id,
        Kind = Kind,
        Center = Center,
        HalfExtents = HalfExtents,
        YawDeg = YawDeg,
        TargetHeight = TargetHeight,
        PadGradeId = PadGradeId,
    };
}

/// <summary>Terrain sculpting, pattern-stamping, and texture-painting brush modes.</summary>
public enum TerrainBrushKind
{
    Raise,
    Lower,
    Smooth,
    Flatten,
    Ramp,
    Ripples,
    Ridges,
    Terraces,
    NoiseErode,
    Crater,
    PaintGrass,
    PaintDry,
    PaintDirt,
    PaintSand,
    PaintRock,
    PaintErase,
    PaintTrees,
    DeleteBrush,
}

/// <summary>
/// Serializable terrain sculpt or texture-paint stroke recorded along a drag path so
/// Undo/Redo and JSON layout save/load replay terrain edits non-destructively over the map seed.
/// </summary>
public sealed class TerrainBrushStroke
{
    public string Id = "";
    public TerrainBrushKind Kind = TerrainBrushKind.Raise;
    public float RadiusM = 36f;
    public float Strength = 0.55f;
    public float Hardness = 0.35f;
    public float TargetHeight;
    public float PatternScaleM = 18f;
    public int TreeSpecies = -1; // -1 = Mixed, 0 = Alder, 1 = Spruce, 2 = Poplar
    public List<Vec2Spec> Points = new();

    public bool IsPaintBrush => Kind is TerrainBrushKind.PaintGrass or TerrainBrushKind.PaintDry
        or TerrainBrushKind.PaintDirt or TerrainBrushKind.PaintSand
        or TerrainBrushKind.PaintRock or TerrainBrushKind.PaintErase
        or TerrainBrushKind.PaintTrees;

    public TerrainBrushStroke Clone() => new()
    {
        Id = Id,
        Kind = Kind,
        RadiusM = RadiusM,
        Strength = Strength,
        Hardness = Hardness,
        TargetHeight = TargetHeight,
        PatternScaleM = PatternScaleM,
        TreeSpecies = TreeSpecies,
        Points = new List<Vec2Spec>(Points),
    };
}

public sealed class IslandLayoutDefinition
{
    public const int CurrentSchemaVersion = 1;

    public static readonly JsonSerializerOptions JsonOpts = new()
    {
        IncludeFields = true,
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public int SchemaVersion = CurrentSchemaVersion;
    public string LayoutId = "custom_island_layout";
    public string Name = "Custom Island Layout";
    public int BaseMapSeed = 11;
    public bool BlankOceanStart = false;
    public bool ReplaceAllProceduralSites = true;
    public List<int> OverriddenLandmasses = new();
    public List<PadGrade> PadGrades = new();
    public List<SurfacePadSpec> SurfacePads = new();
    public List<TerrainBrushStroke> TerrainStrokes = new();
    public List<NetworkPolylineSpec> Networks = new();
    public List<PlacedBuildingSpec> Buildings = new();
    public List<StampPlacementSpec> Stamps = new();

    private int _nextIdSeq = 1;

    public bool IsLandmassOverridden(int landmass) =>
        ReplaceAllProceduralSites || (landmass >= 0 && OverriddenLandmasses.Contains(landmass));

    public string NextBuildingId()
    {
        while (true)
        {
            string candidate = $"bld_{_nextIdSeq++}";
            bool exists = false;
            foreach (var b in Buildings)
            {
                if (string.Equals(b?.Id, candidate, StringComparison.OrdinalIgnoreCase))
                {
                    exists = true;
                    break;
                }
            }
            if (!exists) return candidate;
        }
    }

    public string NextPadId()
    {
        while (true)
        {
            string candidate = $"pad_{_nextIdSeq++}";
            bool exists = false;
            foreach (var p in PadGrades)
            {
                if (string.Equals(p?.Id, candidate, StringComparison.OrdinalIgnoreCase))
                {
                    exists = true;
                    break;
                }
            }
            if (!exists) return candidate;
        }
    }

    public string NextNetworkId()
    {
        while (true)
        {
            string candidate = $"net_{_nextIdSeq++}";
            bool exists = false;
            foreach (var n in Networks)
            {
                if (string.Equals(n?.Id, candidate, StringComparison.OrdinalIgnoreCase))
                {
                    exists = true;
                    break;
                }
            }
            if (!exists) return candidate;
        }
    }

    public string NextSurfacePadId()
    {
        while (true)
        {
            string candidate = $"surf_{_nextIdSeq++}";
            bool exists = false;
            foreach (var s in SurfacePads)
            {
                if (string.Equals(s?.Id, candidate, StringComparison.OrdinalIgnoreCase))
                {
                    exists = true;
                    break;
                }
            }
            if (!exists) return candidate;
        }
    }

    public string NextStrokeId()
    {
        while (true)
        {
            string candidate = $"trk_{_nextIdSeq++}";
            bool exists = false;
            foreach (var s in TerrainStrokes)
            {
                if (string.Equals(s?.Id, candidate, StringComparison.OrdinalIgnoreCase))
                {
                    exists = true;
                    break;
                }
            }
            if (!exists) return candidate;
        }
    }

    public IslandLayoutDefinition Clone()
    {
        var copy = new IslandLayoutDefinition
        {
            SchemaVersion = SchemaVersion,
            LayoutId = LayoutId,
            Name = Name,
            BaseMapSeed = BaseMapSeed,
            BlankOceanStart = BlankOceanStart,
            ReplaceAllProceduralSites = ReplaceAllProceduralSites,
            OverriddenLandmasses = new List<int>(OverriddenLandmasses),
            _nextIdSeq = _nextIdSeq,
        };
        foreach (var p in PadGrades)
            if (p != null) copy.PadGrades.Add(p.Clone());
        foreach (var sp in SurfacePads)
            if (sp != null) copy.SurfacePads.Add(sp.Clone());
        foreach (var ts in TerrainStrokes)
            if (ts != null) copy.TerrainStrokes.Add(ts.Clone());
        foreach (var n in Networks)
            if (n != null) copy.Networks.Add(n.Clone());
        foreach (var b in Buildings)
            if (b != null) copy.Buildings.Add(b.Clone());
        foreach (var s in Stamps)
            if (s != null) copy.Stamps.Add(s.Clone());
        return copy;
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOpts);

    public static IslandLayoutDefinition FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new IslandLayoutDefinition();

        var def = JsonSerializer.Deserialize<IslandLayoutDefinition>(json, JsonOpts) ?? new IslandLayoutDefinition();
        def.OverriddenLandmasses ??= new List<int>();
        def.PadGrades ??= new List<PadGrade>();
        def.SurfacePads ??= new List<SurfacePadSpec>();
        def.Networks ??= new List<NetworkPolylineSpec>();
        def.Buildings ??= new List<PlacedBuildingSpec>();
        def.Stamps ??= new List<StampPlacementSpec>();
        def.EnsureIds();
        return def;
    }

    public void EnsureIds()
    {
        for (int i = 0; i < PadGrades.Count; i++)
        {
            var p = PadGrades[i];
            if (p != null && string.IsNullOrWhiteSpace(p.Id))
                p.Id = NextPadId();
        }
        for (int i = 0; i < SurfacePads.Count; i++)
        {
            var sp = SurfacePads[i];
            if (sp != null && string.IsNullOrWhiteSpace(sp.Id))
                sp.Id = NextSurfacePadId();
        }
        for (int i = 0; i < Buildings.Count; i++)
        {
            var b = Buildings[i];
            if (b != null && string.IsNullOrWhiteSpace(b.Id))
                b.Id = NextBuildingId();
        }
        for (int i = 0; i < Networks.Count; i++)
        {
            var n = Networks[i];
            if (n != null && string.IsNullOrWhiteSpace(n.Id))
                n.Id = NextNetworkId();
        }
    }

    public static IslandLayoutDefinition LoadFromFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        string json = ReadText(path);
        return json == null ? null : FromJson(json);
    }

    public Error SaveToFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return Error.InvalidParameter;
        EnsureIds();
        string json = ToJson();

        if (path.StartsWith("res://", StringComparison.OrdinalIgnoreCase) || path.StartsWith("user://", StringComparison.OrdinalIgnoreCase))
        {
            string dir = path.GetBaseDir();
            if (!string.IsNullOrEmpty(dir))
                DirAccess.MakeDirRecursiveAbsolute(dir);
            using var f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
            if (f == null) return FileAccess.GetOpenError();
            f.StoreString(json);
            return Error.Ok;
        }

        string sysDir = System.IO.Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(sysDir))
            System.IO.Directory.CreateDirectory(sysDir);
        System.IO.File.WriteAllText(path, json);
        return Error.Ok;
    }

    private static string ReadText(string path)
    {
        if (FileAccess.FileExists(path))
        {
            using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
            return f?.GetAsText();
        }
        if (System.IO.File.Exists(path))
            return System.IO.File.ReadAllText(path);
        return null;
    }
}
