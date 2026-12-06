using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.World.Theater;

namespace NavalWargame.Ships;

/// <summary>
/// Populates <c>Cargo_Bay_1..7</c> empties on <c>cargo_ship.gltf</c> (and shore container yards)
/// with deterministic seeded multi-color 40-ft ISO containers (<c>props/containers/container_*.gltf</c>),
/// tapered by bay to preserve forward bridge sightlines.
/// </summary>
public partial class CargoContainerStack : Node3D
{
    public const string ContainerDir = "res://assets/props/containers";
    public const float ContainerWidthM = 2.54f;
    public const float ContainerHeightM = 2.59f;
    public const float ContainerLengthM = 12.30f;

    public static readonly string[] ContainerPaths =
    {
        $"{ContainerDir}/container_blue.gltf",
        $"{ContainerDir}/container_green.gltf",
        $"{ContainerDir}/container_navy.gltf",
        $"{ContainerDir}/container_orange.gltf",
        $"{ContainerDir}/container_red.gltf",
        $"{ContainerDir}/container_white.gltf",
    };

    private static readonly int[] ShipBayMaxTiers = { 5, 4, 4, 3, 3, 2, 2 };
    private static readonly float[] StandardRowX = { -7.62f, -5.08f, -2.54f, 0f, 2.54f, 5.08f, 7.62f };
    private static readonly float[] BowRowX = { -5.08f, -2.54f, 0f, 2.54f, 5.08f };
    private static readonly Mesh[] CachedContainerMeshes = new Mesh[ContainerPaths.Length];

    /// <summary>Target cargo_ship model root whose <c>Cargo_Bay_1..7</c> empties receive stacks.</summary>
    public Node3D ModelRoot { get; set; }

    /// <summary>Deterministic key (typically ship name + world seed) used to seed bay fill patterns.</summary>
    public string SeedKey { get; set; } = "CargoShip";

    /// <summary>Load factor in [0.15..1.0]; lower values produce sparser partial-load silhouettes.</summary>
    public float FillFactor { get; set; } = 0.78f;

    /// <summary>Maximum draw distance in metres for container batches.</summary>
    public float VisibilityRangeEndM { get; set; } = 2400f;

    public override void _Ready()
    {
        if (ModelRoot == null) return;
        PopulateShipBays();
    }

    /// <summary>Attaches a <see cref="CargoContainerStack"/> to a spawned <c>cargo_ship.gltf</c> instance.</summary>
    public static CargoContainerStack Attach(Ship ship, Node3D modelRoot)
    {
        if (ship == null || modelRoot == null) return null;
        if (modelRoot.FindChild("CargoContainerStack", recursive: false, owned: false) != null)
            return null;

        ulong h = SiteAssetHooks.StableHash(ship.Name);
        float fill = 0.55f + ((h % 38u) / 100f); // deterministic 55%..92% varied cargo silhouette
        var stack = new CargoContainerStack
        {
            Name = "CargoContainerStack",
            ModelRoot = modelRoot,
            SeedKey = ship.Name,
            FillFactor = fill,
            VisibilityRangeEndM = 2400f,
        };
        modelRoot.AddChild(stack);
        return stack;
    }

    private void PopulateShipBays()
    {
        var rng = SiteAssetHooks.MakeRng(11, $"ship:{SeedKey}");
        var placementsByColor = CreateColorBuckets();

        for (int bay = 1; bay <= 7; bay++)
        {
            Node3D bayNode = ModelRoot.FindChild($"Cargo_Bay_{bay}", recursive: true, owned: false) as Node3D;
            if (bayNode == null) continue;

            // Convert bay offset into ModelRoot space so all bays merge cleanly into 6 MultiMesh batches.
            Transform3D bayToModel = ModelRoot.GlobalTransform.AffineInverse() * bayNode.GlobalTransform;
            if (!IsInsideTree() || !ModelRoot.IsInsideTree())
                bayToModel = new Transform3D(Basis.Identity, bayNode.Position);

            int maxTiers = ShipBayMaxTiers[bay - 1];
            float[] rows = bay >= 6 ? BowRowX : StandardRowX;
            bool bowBay = bay >= 6;
            float fillBias = bowBay ? FillFactor * 0.85f : FillFactor;

            for (int r = 0; r < rows.Length; r++)
            {
                float x = rows[r];
                // Outer slots sit slightly lower than center columns for realistic trim & crane access
                int colPenalty = Mathf.Abs(x) > 5.5f ? 1 : 0;
                int colMax = Mathf.Max(0, maxTiers - colPenalty);
                if (colMax <= 0 || rng.Randf() > fillBias + 0.12f) continue;

                int tiers = rng.RandiRange(Mathf.Max(1, colMax - 2), colMax);
                for (int t = 0; t < tiers; t++)
                {
                    if (t == tiers - 1 && rng.Randf() > fillBias) continue;
                    int colorIdx = rng.RandiRange(0, ContainerPaths.Length - 1);
                    float yawJitter = rng.Randf() < 0.5f ? 0f : Mathf.Pi; // occasional reversed container doors
                    Transform3D localXf = new(new Basis(Vector3.Up, yawJitter), new Vector3(x, t * ContainerHeightM, 0f));
                    placementsByColor[colorIdx].Add(bayToModel * localXf);
                }
            }
        }

        EmitColorBatches(this, placementsByColor, VisibilityRangeEndM);
    }

    /// <summary>
    /// Stamps a deterministic stacked shore container yard (20ft-aligned rows of 40ft boxes) under
    /// <paramref name="parent"/> for Depot, Pier, and Harbour sites.
    /// </summary>
    public static Node3D CreateShoreYard(
        string name,
        Vector3 localOrigin,
        Basis yardBasis,
        int rowsX,
        int baysZ,
        int maxTiers,
        int worldSeed,
        string siteKey,
        float spacingXM = 2.95f,
        float spacingZM = 13.6f,
        float fillChance = 0.72f,
        float visibilityEndM = 2800f,
        Func<Vector3, bool> canPlaceWorld = null,
        Func<Vector3, float> sampleWorldY = null)
    {
        var root = new Node3D
        {
            Name = name,
            Position = localOrigin,
            Basis = yardBasis,
        };

        var rng = SiteAssetHooks.MakeRng(worldSeed, $"yard:{siteKey}:{name}");
        var placementsByColor = CreateColorBuckets();

        float startX = -(rowsX - 1) * spacingXM * 0.5f;
        float startZ = -(baysZ - 1) * spacingZM * 0.5f;
        int totalPlaced = 0;

        for (int ix = 0; ix < rowsX; ix++)
        {
            for (int iz = 0; iz < baysZ; iz++)
            {
                if (rng.Randf() > fillChance) continue;
                Vector3 localCell = new(startX + ix * spacingXM, 0f, startZ + iz * spacingZM);
                Vector3 worldGuess = localOrigin + yardBasis * localCell;
                if (canPlaceWorld != null && !canPlaceWorld(worldGuess))
                    continue;

                float cellBaseY = sampleWorldY != null ? (sampleWorldY(worldGuess) - localOrigin.Y) : 0f;
                int stackHeight = rng.RandiRange(1, Mathf.Max(1, maxTiers));
                for (int t = 0; t < stackHeight; t++)
                {
                    int colorIdx = rng.RandiRange(0, ContainerPaths.Length - 1);
                    float yaw = rng.Randf() < 0.5f ? 0f : Mathf.Pi;
                    Transform3D cellXf = new(new Basis(Vector3.Up, yaw), localCell + new Vector3(0f, cellBaseY + t * ContainerHeightM, 0f));
                    placementsByColor[colorIdx].Add(cellXf);
                    totalPlaced++;
                }
            }
        }

        if (totalPlaced > 0)
            EmitColorBatches(root, placementsByColor, visibilityEndM);
        return root;
    }

    private static List<Transform3D>[] CreateColorBuckets()
    {
        var buckets = new List<Transform3D>[ContainerPaths.Length];
        for (int i = 0; i < buckets.Length; i++)
            buckets[i] = new List<Transform3D>();
        return buckets;
    }

    private static void EmitColorBatches(Node3D host, List<Transform3D>[] buckets, float visibilityEndM)
    {
        for (int colorIdx = 0; colorIdx < buckets.Length; colorIdx++)
        {
            List<Transform3D> transforms = buckets[colorIdx];
            if (transforms.Count == 0) continue;

            Mesh mesh = GetContainerMesh(colorIdx);
            if (mesh == null) continue;

            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = mesh,
                InstanceCount = transforms.Count,
            };
            for (int i = 0; i < transforms.Count; i++)
                mm.SetInstanceTransform(i, transforms[i]);

            var mmi = new MultiMeshInstance3D
            {
                Name = $"Containers_{colorIdx}",
                Multimesh = mm,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
                VisibilityRangeEnd = visibilityEndM,
                VisibilityRangeEndMargin = 150f,
                VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self,
            };
            host.AddChild(mmi);
        }
    }

    private static Mesh GetContainerMesh(int colorIdx)
    {
        if (CachedContainerMeshes[colorIdx] != null)
            return CachedContainerMeshes[colorIdx];

        PackedScene ps = SiteAssetHooks.LoadScene(ContainerPaths[colorIdx]);
        if (ps == null) return null;

        Node3D inst = ps.Instantiate<Node3D>();
        if (inst == null) return null;

        Mesh found = FindFirstMesh(inst);
        inst.Free();
        if (found != null)
            CachedContainerMeshes[colorIdx] = found;
        return found;
    }

    private static Mesh FindFirstMesh(Node root)
    {
        if (root is MeshInstance3D mi && mi.Mesh != null)
            return mi.Mesh;
        foreach (Node child in root.GetChildren())
        {
            Mesh found = FindFirstMesh(child);
            if (found != null) return found;
        }
        return null;
    }
}
