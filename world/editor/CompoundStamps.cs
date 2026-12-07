using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using NavalWargame.World.Scenarios;

namespace NavalWargame.World.Editor;

/// <summary>Single building entry inside a reusable <see cref="CompoundStampDefinition"/>.</summary>
public sealed class StampBuildingItem
{
    public string AssetPath = "";
    public Vec3Spec LocalOffset;
    public float LocalYawDeg;
    public SiteRole? SiteRole;
    public bool AutoFlattenPad = true;
    public bool LockExplicitY;
}

/// <summary>Single modular network entry inside a reusable <see cref="CompoundStampDefinition"/>.</summary>
public sealed class StampNetworkItem
{
    public NetworkKind Kind = NetworkKind.AsphaltRoad;
    public List<Vec3Spec> LocalPoints = new();
    public bool Closed;
    public bool UseHvTowers;
    public bool IsQuay;
}

/// <summary>
/// Serializable multi-building + network prefab compound that stamps atomically into an
/// <see cref="IslandLayoutDefinition"/> with a single click (and single undo step).
/// </summary>
public sealed class CompoundStampDefinition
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
    public string Id = "";
    public string DisplayName = "";
    public string Description = "";
    public string CategoryTab = "MILITARY";
    public string PreviewAssetPath = "";
    public SiteRole PrimaryRole = SiteRole.Base;
    public PlacementDomain Domain = PlacementDomain.Land;
    public bool AutoFlattenCompound = true;
    public List<StampBuildingItem> Buildings = new();
    public List<StampNetworkItem> Networks = new();

    public string ToJson() => JsonSerializer.Serialize(this, JsonOpts);

    public static CompoundStampDefinition FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new CompoundStampDefinition();
        var def = JsonSerializer.Deserialize<CompoundStampDefinition>(json, JsonOpts) ?? new CompoundStampDefinition();
        def.Buildings ??= new List<StampBuildingItem>();
        def.Networks ??= new List<StampNetworkItem>();
        return def;
    }

    public Error SaveToFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return Error.InvalidParameter;
        string json = ToJson();
        if (path.StartsWith("res://", StringComparison.OrdinalIgnoreCase) || path.StartsWith("user://", StringComparison.OrdinalIgnoreCase))
        {
            string dir = path.GetBaseDir();
            if (!string.IsNullOrEmpty(dir))
                DirAccess.MakeDirRecursiveAbsolute(dir);
            using var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Write);
            if (f == null) return Godot.FileAccess.GetOpenError();
            f.StoreString(json);
            return Error.Ok;
        }
        string sysDir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(sysDir))
            Directory.CreateDirectory(sysDir);
        File.WriteAllText(path, json);
        return Error.Ok;
    }

    public static CompoundStampDefinition LoadFromFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (Godot.FileAccess.FileExists(path))
        {
            using var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
            return f == null ? null : FromJson(f.GetAsText());
        }
        if (File.Exists(path))
            return FromJson(File.ReadAllText(path));
        return null;
    }
}

/// <summary>
/// Library of the 5 built-in 1-click compound prefab stamps plus custom user stamp save/load
/// (<c>user://stamps/&lt;name&gt;.json</c>) and atomic <see cref="IslandLayoutDefinition"/> stamping.
/// </summary>
public static class CompoundStamps
{
    public const string UserStampsDir = "user://stamps";

    public const string MountainRadarId = "mountain_radar_station";
    public const string MunitionsDepotId = "munitions_fuel_depot";
    public const string NavalPierId = "naval_pier_complex";
    public const string EaboBatteryId = "eabo_missile_battery";
    public const string FishingHamletId = "coastal_fishing_hamlet";

    private static readonly CompoundStampDefinition[] _builtIn = BuildBuiltInStamps();

    public static IReadOnlyList<CompoundStampDefinition> BuiltIn => _builtIn;

    public static CompoundStampDefinition Find(string idOrName)
    {
        if (string.IsNullOrWhiteSpace(idOrName)) return null;
        foreach (var s in _builtIn)
        {
            if (string.Equals(s.Id, idOrName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(s.DisplayName, idOrName, StringComparison.OrdinalIgnoreCase))
                return s;
        }
        foreach (var s in LoadAllUserStamps())
        {
            if (string.Equals(s.Id, idOrName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(s.DisplayName, idOrName, StringComparison.OrdinalIgnoreCase))
                return s;
        }
        return null;
    }

    public static bool IsUserStamp(string idOrName)
    {
        if (string.IsNullOrWhiteSpace(idOrName)) return false;
        foreach (var s in _builtIn)
        {
            if (string.Equals(s.Id, idOrName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(s.DisplayName, idOrName, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    public static bool DeleteUserStamp(string idOrName)
    {
        if (!IsUserStamp(idOrName)) return false;
        string absDir = ProjectSettings.GlobalizePath(UserStampsDir);
        if (!Directory.Exists(absDir)) return false;

        bool deleted = false;
        foreach (string file in Directory.GetFiles(absDir, "*.json", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var def = CompoundStampDefinition.LoadFromFile(file);
                string stem = Path.GetFileNameWithoutExtension(file);
                if ((def != null && (string.Equals(def.Id, idOrName, StringComparison.OrdinalIgnoreCase)
                                  || string.Equals(def.DisplayName, idOrName, StringComparison.OrdinalIgnoreCase)))
                    || string.Equals(stem, idOrName, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(file);
                    deleted = true;
                }
            }
            catch (Exception ex)
            {
                GD.PushWarning($"CompoundStamps: failed to delete '{file}': {ex.Message}");
            }
        }
        return deleted;
    }

    public static List<CompoundStampDefinition> GetAll()
    {
        var list = new List<CompoundStampDefinition>(_builtIn);
        list.AddRange(LoadAllUserStamps());
        return list;
    }

    public static List<CompoundStampDefinition> LoadAllUserStamps()
    {
        var list = new List<CompoundStampDefinition>();
        string absDir = ProjectSettings.GlobalizePath(UserStampsDir);
        if (!Directory.Exists(absDir)) return list;

        foreach (string file in Directory.GetFiles(absDir, "*.json", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var def = CompoundStampDefinition.LoadFromFile(file);
                if (def != null && !string.IsNullOrWhiteSpace(def.Id))
                    list.Add(def);
            }
            catch (Exception ex)
            {
                GD.PushWarning($"CompoundStamps: failed to load '{file}': {ex.Message}");
            }
        }
        return list;
    }

    public static string SaveUserStamp(CompoundStampDefinition stamp)
    {
        if (stamp == null) return "";
        string safeId = SanitizeId(string.IsNullOrWhiteSpace(stamp.Id) ? stamp.DisplayName : stamp.Id);
        stamp.Id = safeId;
        if (string.IsNullOrWhiteSpace(stamp.DisplayName))
            stamp.DisplayName = safeId.Replace('_', ' ');
        string path = $"{UserStampsDir}/{safeId}.json";
        return stamp.SaveToFile(path) == Error.Ok ? path : "";
    }

    /// <summary>Creates a custom reusable stamp centered around the centroid of selected buildings/networks.</summary>
    public static CompoundStampDefinition CreateFromSelection(
        string name,
        IReadOnlyList<PlacedBuildingSpec> buildings,
        IReadOnlyList<NetworkPolylineSpec> networks = null,
        string categoryTab = "MILITARY")
    {
        string safeId = SanitizeId(name);
        var stamp = new CompoundStampDefinition
        {
            Id = safeId,
            DisplayName = string.IsNullOrWhiteSpace(name) ? "Custom Stamp" : name.Trim(),
            Description = "User-saved compound stamp.",
            CategoryTab = string.IsNullOrWhiteSpace(categoryTab) ? "MILITARY" : categoryTab,
            AutoFlattenCompound = true,
        };

        Vector2 sumXZ = Vector2.Zero;
        int count = 0;
        if (buildings != null)
        {
            foreach (var b in buildings)
            {
                if (b == null) continue;
                sumXZ += new Vector2(b.Position.X, b.Position.Z);
                count++;
            }
        }
        if (count == 0 && networks != null)
        {
            foreach (var n in networks)
            {
                if (n?.Points == null) continue;
                foreach (var p in n.Points)
                {
                    sumXZ += new Vector2(p.X, p.Z);
                    count++;
                }
            }
        }
        Vector2 centroid = count > 0 ? sumXZ / count : Vector2.Zero;

        if (buildings != null)
        {
            foreach (var b in buildings)
            {
                if (b == null) continue;
                var entry = IslandAssetCatalog.Resolve(b.AssetPath);
                if (string.IsNullOrEmpty(stamp.PreviewAssetPath))
                {
                    stamp.PreviewAssetPath = entry.AssetPath;
                    stamp.PrimaryRole = b.EffectiveSiteRole(entry);
                    stamp.Domain = entry.Domain;
                }
                stamp.Buildings.Add(new StampBuildingItem
                {
                    AssetPath = entry.AssetPath,
                    LocalOffset = new Vec3Spec(b.Position.X - centroid.X, b.LockExplicitY ? b.Position.Y : 0f, b.Position.Z - centroid.Y),
                    LocalYawDeg = b.YawDeg,
                    SiteRole = b.SiteRole,
                    AutoFlattenPad = entry.AutoFlattenPad,
                    LockExplicitY = b.LockExplicitY,
                });
            }
        }

        if (networks != null)
        {
            foreach (var n in networks)
            {
                if (n?.Points == null || n.Points.Count < 2) continue;
                var item = new StampNetworkItem
                {
                    Kind = n.Kind,
                    Closed = n.Closed,
                    UseHvTowers = n.UseHvTowers,
                    IsQuay = n.IsQuay,
                };
                foreach (var p in n.Points)
                    item.LocalPoints.Add(new Vec3Spec(p.X - centroid.X, 0f, p.Z - centroid.Y));
                stamp.Networks.Add(item);
            }
        }

        return stamp;
    }

    /// <summary>
    /// Stamps <paramref name="stamp"/> into <paramref name="layout"/> at <paramref name="worldOrigin"/>
    /// rotated by <paramref name="yawDeg"/>, creating buildings, networks, and auto-flatten pads.
    /// When <paramref name="undoStack"/> is supplied, pushes a single atomic <see cref="CompositeLayoutCommand"/>.
    /// </summary>
    public static (List<PlacedBuildingSpec> buildings, List<NetworkPolylineSpec> networks, List<PadGrade> pads) StampIntoLayout(
        CompoundStampDefinition stamp,
        IslandLayoutDefinition layout,
        Vector3 worldOrigin,
        float yawDeg,
        int side,
        Func<Vector2, float> sampleHeight = null,
        string siteNameOverride = "",
        LayoutUndoStack undoStack = null)
    {
        var outBuildings = new List<PlacedBuildingSpec>();
        var outNetworks = new List<NetworkPolylineSpec>();
        var outPads = new List<PadGrade>();
        if (stamp == null || layout == null)
            return (outBuildings, outNetworks, outPads);

        layout.EnsureIds();
        TerrainGrader.LocalAxesXZ(yawDeg, out Vector2 ax, out Vector2 az);
        Vector2 originXZ = new(worldOrigin.X, worldOrigin.Z);

        float baseY = stamp.Domain is PlacementDomain.Waterline or PlacementDomain.OpenWater
            ? 0f
            : (sampleHeight != null ? MathF.Max(sampleHeight(originXZ), 1.5f) : worldOrigin.Y);

        string groupSiteName = !string.IsNullOrWhiteSpace(siteNameOverride)
            ? siteNameOverride
            : $"{stamp.Id}_{layout.Stamps.Count + 1}";

        var commands = new List<ILayoutCommand>();

        foreach (var item in stamp.Buildings)
        {
            var entry = IslandAssetCatalog.Resolve(item.AssetPath);
            Vector2 wXZ = originXZ + ax * item.LocalOffset.X + az * item.LocalOffset.Z;
            float wYaw = SnapEngine.NormalizeYawDeg(yawDeg + item.LocalYawDeg);
            SiteRole role = item.SiteRole ?? entry.DefaultSiteRole;

            float y;
            if (item.LockExplicitY)
                y = item.LocalOffset.Y;
            else if (entry.Domain is PlacementDomain.Waterline or PlacementDomain.OpenWater)
                y = 0f;
            else if (stamp.AutoFlattenCompound && item.AutoFlattenPad)
                y = baseY;
            else
                y = sampleHeight != null ? sampleHeight(wXZ) : baseY;

            PadGrade pad = null;
            if (item.AutoFlattenPad && entry.Domain == PlacementDomain.Land)
            {
                pad = TerrainGrader.CreatePadForBuilding(entry, wXZ, wYaw, y, padMarginM: 8f, id: layout.NextPadId());
                outPads.Add(pad);
            }

            var b = new PlacedBuildingSpec
            {
                Id = layout.NextBuildingId(),
                AssetPath = entry.AssetPath,
                Position = new Vec3Spec(wXZ.X, y, wXZ.Y),
                YawDeg = wYaw,
                SiteRole = role,
                Side = role == SiteRole.Civilian ? -1 : side,
                SiteName = (role != SiteRole.Prop && role != SiteRole.Civilian) ? groupSiteName : "",
                PadGradeId = pad?.Id ?? "",
                LockExplicitY = item.LockExplicitY,
            };
            outBuildings.Add(b);
            commands.Add(new AddBuildingCommand(b, pad));
        }

        foreach (var nItem in stamp.Networks)
        {
            if (nItem.LocalPoints == null || nItem.LocalPoints.Count < 2) continue;
            var poly = new NetworkPolylineSpec
            {
                Id = layout.NextNetworkId(),
                Kind = nItem.Kind,
                Closed = nItem.Closed,
                UseHvTowers = nItem.UseHvTowers,
                IsQuay = nItem.IsQuay,
                Side = side,
                SiteName = groupSiteName,
            };
            foreach (var lp in nItem.LocalPoints)
            {
                Vector2 wXZ = originXZ + ax * lp.X + az * lp.Z;
                float py = nItem.Kind is NetworkKind.PierQuay or NetworkKind.Breakwater
                    ? 0f
                    : (sampleHeight != null ? sampleHeight(wXZ) : baseY);
                poly.Points.Add(new Vec3Spec(wXZ.X, py, wXZ.Y));
            }
            outNetworks.Add(poly);
            commands.Add(new AddNetworkCommand(poly));
        }

        layout.Stamps.Add(new StampPlacementSpec
        {
            Id = $"stamp_{layout.Stamps.Count + 1}",
            StampName = stamp.Id,
            Position = new Vec3Spec(originXZ.X, baseY, originXZ.Y),
            YawDeg = yawDeg,
        });

        var batch = new CompositeLayoutCommand($"Stamp {stamp.DisplayName}", commands.ToArray());
        if (undoStack != null)
            undoStack.Execute(batch, layout);
        else
            batch.Execute(layout);

        return (outBuildings, outNetworks, outPads);
    }

    private static string SanitizeId(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "custom_stamp";
        var chars = new List<char>(raw.Length);
        foreach (char c in raw.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || c == '_' || c == '-')
                chars.Add(c);
            else if (c == ' ')
                chars.Add('_');
        }
        return chars.Count > 0 ? new string(chars.ToArray()) : "custom_stamp";
    }

    private static CompoundStampDefinition[] BuildBuiltInStamps() => new[]
    {
        // 1. Mountain Radar Station
        new CompoundStampDefinition
        {
            Id = MountainRadarId,
            DisplayName = "Mountain Radar Station",
            Description = "Hardened coastal OTH radar cluster with tall radome, lattice comms mast, generator & security fence.",
            CategoryTab = "MILITARY",
            PreviewAssetPath = "res://assets/buildings/radomes/radome_tower_tall.gltf",
            PrimaryRole = SiteRole.Radar,
            Domain = PlacementDomain.Land,
            AutoFlattenCompound = true,
            Buildings = new List<StampBuildingItem>
            {
                new() { AssetPath = "res://assets/buildings/radomes/radome_bunker_cluster.gltf", LocalOffset = new Vec3Spec(0f, 0f, 0f), LocalYawDeg = 0f, SiteRole = SiteRole.Radar },
                new() { AssetPath = "res://assets/buildings/radomes/radome_tower_tall.gltf", LocalOffset = new Vec3Spec(-24f, 0f, 12f), LocalYawDeg = 0f, SiteRole = SiteRole.Radar },
                new() { AssetPath = "res://assets/buildings/comms/comms_mast_lattice.gltf", LocalOffset = new Vec3Spec(24f, 0f, -10f), LocalYawDeg = 0f, SiteRole = SiteRole.Radar },
                new() { AssetPath = "res://assets/buildings/power/diesel_generator_mobile.gltf", LocalOffset = new Vec3Spec(-14f, 0f, -18f), LocalYawDeg = 90f, SiteRole = SiteRole.Radar },
            },
            Networks = new List<StampNetworkItem>
            {
                new()
                {
                    Kind = NetworkKind.PerimeterFence,
                    Closed = true,
                    LocalPoints = new List<Vec3Spec>
                    {
                        new(-36f, 0f, -30f),
                        new(36f, 0f, -30f),
                        new(36f, 0f, 30f),
                        new(-36f, 0f, 30f),
                    },
                },
            },
        },

        // 2. Munitions & Fuel Depot
        new CompoundStampDefinition
        {
            Id = MunitionsDepotId,
            DisplayName = "Munitions & Fuel Depot",
            Description = "3x earth-covered ammo igloos, twin fuel tanks, port warehouse, ISO containers & access road stub.",
            CategoryTab = "BUILDINGS",
            PreviewAssetPath = "res://assets/buildings/ammo_igloo/ammo_igloo.gltf",
            PrimaryRole = SiteRole.Depot,
            Domain = PlacementDomain.Land,
            AutoFlattenCompound = true,
            Buildings = new List<StampBuildingItem>
            {
                new() { AssetPath = "res://assets/buildings/ammo_igloo/ammo_igloo.gltf", LocalOffset = new Vec3Spec(-38f, 0f, -26f), LocalYawDeg = 0f, SiteRole = SiteRole.Depot },
                new() { AssetPath = "res://assets/buildings/ammo_igloo/ammo_igloo.gltf", LocalOffset = new Vec3Spec(0f, 0f, -26f), LocalYawDeg = 0f, SiteRole = SiteRole.Depot },
                new() { AssetPath = "res://assets/buildings/ammo_igloo/ammo_igloo.gltf", LocalOffset = new Vec3Spec(38f, 0f, -26f), LocalYawDeg = 0f, SiteRole = SiteRole.Depot },
                new() { AssetPath = "res://assets/buildings/silos/silo_fuel_twin.gltf", LocalOffset = new Vec3Spec(34f, 0f, 24f), LocalYawDeg = 0f, SiteRole = SiteRole.Depot },
                new() { AssetPath = "res://assets/buildings/warehouses/warehouse_large.gltf", LocalOffset = new Vec3Spec(-26f, 0f, 34f), LocalYawDeg = 0f, SiteRole = SiteRole.Depot },
                new() { AssetPath = "res://assets/props/containers/container_orange.gltf", LocalOffset = new Vec3Spec(8f, 0f, 22f), LocalYawDeg = 0f, SiteRole = SiteRole.Prop, AutoFlattenPad = false },
                new() { AssetPath = "res://assets/props/containers/container_blue.gltf", LocalOffset = new Vec3Spec(12f, 0f, 22f), LocalYawDeg = 0f, SiteRole = SiteRole.Prop, AutoFlattenPad = false },
                new() { AssetPath = "res://assets/props/containers/container_green.gltf", LocalOffset = new Vec3Spec(16f, 0f, 22f), LocalYawDeg = 0f, SiteRole = SiteRole.Prop, AutoFlattenPad = false },
            },
            Networks = new List<StampNetworkItem>
            {
                new()
                {
                    Kind = NetworkKind.AsphaltRoad,
                    LocalPoints = new List<Vec3Spec> { new(-60f, 0f, 4f), new(60f, 0f, 4f) },
                },
            },
        },

        // 3. Naval Pier Complex
        new CompoundStampDefinition
        {
            Id = NavalPierId,
            DisplayName = "Naval Pier Complex",
            Description = "Concrete quay wall, deep-water pier finger with endcap, STS gantry crane, depot warehouse & containers.",
            CategoryTab = "BUILDINGS",
            PreviewAssetPath = "res://assets/buildings/pier/pier_straight.gltf",
            PrimaryRole = SiteRole.Pier,
            Domain = PlacementDomain.Waterline,
            AutoFlattenCompound = false,
            Buildings = new List<StampBuildingItem>
            {
                new() { AssetPath = "res://assets/buildings/pier/quay_wall_straight.gltf", LocalOffset = new Vec3Spec(-20f, 0f, 0f), LocalYawDeg = 90f, SiteRole = SiteRole.Pier, AutoFlattenPad = false },
                new() { AssetPath = "res://assets/buildings/pier/quay_wall_straight.gltf", LocalOffset = new Vec3Spec(20f, 0f, 0f), LocalYawDeg = 90f, SiteRole = SiteRole.Pier, AutoFlattenPad = false },
                new() { AssetPath = "res://assets/buildings/pier/pier_straight.gltf", LocalOffset = new Vec3Spec(0f, 0f, -30f), LocalYawDeg = 0f, SiteRole = SiteRole.Pier, AutoFlattenPad = false },
                new() { AssetPath = "res://assets/buildings/pier/pier_endcap.gltf", LocalOffset = new Vec3Spec(0f, 0f, -60f), LocalYawDeg = 0f, SiteRole = SiteRole.Pier, AutoFlattenPad = false },
                new() { AssetPath = "res://assets/buildings/cranes/crane_sts_blue.gltf", LocalOffset = new Vec3Spec(0f, 2.6f, -24f), LocalYawDeg = 90f, SiteRole = SiteRole.Pier, AutoFlattenPad = false, LockExplicitY = true },
                new() { AssetPath = "res://assets/buildings/warehouses/warehouse_medium.gltf", LocalOffset = new Vec3Spec(-22f, 0f, 36f), LocalYawDeg = 0f, SiteRole = SiteRole.Pier, AutoFlattenPad = true },
                new() { AssetPath = "res://assets/props/containers/container_red.gltf", LocalOffset = new Vec3Spec(16f, 0f, 26f), LocalYawDeg = 0f, SiteRole = SiteRole.Prop, AutoFlattenPad = false },
                new() { AssetPath = "res://assets/props/containers/container_navy.gltf", LocalOffset = new Vec3Spec(20f, 0f, 26f), LocalYawDeg = 0f, SiteRole = SiteRole.Prop, AutoFlattenPad = false },
            },
        },

        // 4. EABO Missile Battery
        new CompoundStampDefinition
        {
            Id = EaboBatteryId,
            DisplayName = "EABO Missile Battery",
            Description = "2x hardened U-shaped vehicle revetments, concrete helipad FARP & mobile generator.",
            CategoryTab = "MILITARY",
            PreviewAssetPath = "res://assets/buildings/perimeter/revetment_u_vehicle.gltf",
            PrimaryRole = SiteRole.Missile,
            Domain = PlacementDomain.Land,
            AutoFlattenCompound = true,
            Buildings = new List<StampBuildingItem>
            {
                new() { AssetPath = "res://assets/buildings/perimeter/revetment_u_vehicle.gltf", LocalOffset = new Vec3Spec(-26f, 0f, 0f), LocalYawDeg = 0f, SiteRole = SiteRole.Missile },
                new() { AssetPath = "res://assets/buildings/perimeter/revetment_u_vehicle.gltf", LocalOffset = new Vec3Spec(26f, 0f, 0f), LocalYawDeg = 0f, SiteRole = SiteRole.Missile },
                new() { AssetPath = "res://assets/buildings/helipad/helipad_concrete.gltf", LocalOffset = new Vec3Spec(0f, 0f, 36f), LocalYawDeg = 0f, SiteRole = SiteRole.Airfield },
                new() { AssetPath = "res://assets/buildings/power/diesel_generator_mobile.gltf", LocalOffset = new Vec3Spec(0f, 0f, -20f), LocalYawDeg = 0f, SiteRole = SiteRole.Missile },
            },
        },

        // 5. Coastal Fishing Hamlet
        new CompoundStampDefinition
        {
            Id = FishingHamletId,
            DisplayName = "Coastal Fishing Hamlet",
            Description = "Neutral coastal houses, wooden fishing jetty & moored harbor tugboat (ROE collateral zone).",
            CategoryTab = "BUILDINGS",
            PreviewAssetPath = "res://assets/buildings/civilian/coastal_house_med.gltf",
            PrimaryRole = SiteRole.Civilian,
            Domain = PlacementDomain.Waterline,
            AutoFlattenCompound = false,
            Buildings = new List<StampBuildingItem>
            {
                new() { AssetPath = "res://assets/buildings/civilian/coastal_house_small.gltf", LocalOffset = new Vec3Spec(-22f, 0f, 22f), LocalYawDeg = 0f, SiteRole = SiteRole.Civilian, AutoFlattenPad = true },
                new() { AssetPath = "res://assets/buildings/civilian/coastal_house_med.gltf", LocalOffset = new Vec3Spec(0f, 0f, 24f), LocalYawDeg = 0f, SiteRole = SiteRole.Civilian, AutoFlattenPad = true },
                new() { AssetPath = "res://assets/buildings/civilian/coastal_house_small.gltf", LocalOffset = new Vec3Spec(22f, 0f, 20f), LocalYawDeg = 0f, SiteRole = SiteRole.Civilian, AutoFlattenPad = true },
                new() { AssetPath = "res://assets/buildings/civilian/fishing_jetty_wood.gltf", LocalOffset = new Vec3Spec(0f, 0f, -10f), LocalYawDeg = 0f, SiteRole = SiteRole.Civilian, AutoFlattenPad = false },
                new() { AssetPath = "res://assets/buildings/civilian/harbor_tug_small.gltf", LocalOffset = new Vec3Spec(10f, 0f, -16f), LocalYawDeg = 0f, SiteRole = SiteRole.Civilian, AutoFlattenPad = false },
            },
        },
    };
}
