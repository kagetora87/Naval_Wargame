using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.World.Theater;

/// <summary>
/// Shared runtime hooks, deterministic hashing, glTF caching, destruction visual swaps
/// (<c>Frag_*</c> to <c>Rubble_Base</c>/<c>Ruin_Base</c>), and animated site/maritime controllers
/// bound during Pass A scene injection.
/// </summary>
public static partial class SiteAssetHooks
{
    public sealed class HelipadHook
    {
        public Node3D SpotNode { get; init; }
        public TheaterSite Site { get; init; }
        public string Label { get; init; } = "";
        public bool IsValid => SpotNode != null && GodotObject.IsInstanceValid(SpotNode) && SpotNode.IsInsideTree();
        public Vector3 WorldPos => IsValid ? SpotNode.GlobalPosition : Vector3.Zero;
        public Basis WorldBasis => IsValid ? SpotNode.GlobalBasis : Basis.Identity;
    }

    public sealed class VehicleBayHook
    {
        public Node3D BayNode { get; init; }
        public TheaterSite Site { get; init; }
        public bool IsValid => BayNode != null && GodotObject.IsInstanceValid(BayNode) && BayNode.IsInsideTree();
        public Vector3 WorldPos => IsValid ? BayNode.GlobalPosition : Vector3.Zero;
        public Vector3 ForwardXZ
        {
            get
            {
                if (!IsValid) return Vector3.Forward;
                Vector3 fwd = -BayNode.GlobalBasis.Z;
                fwd.Y = 0f;
                return fwd.LengthSquared() > 1e-6f ? fwd.Normalized() : Vector3.Forward;
            }
        }
    }

    public sealed class DockBerthHook
    {
        public Node3D BerthNode { get; init; }
        public Node3D CaissonSlide { get; init; }
        public TheaterSite Site { get; init; }
        public bool IsValid => BerthNode != null && GodotObject.IsInstanceValid(BerthNode) && BerthNode.IsInsideTree();
        public Vector3 WorldPos => IsValid ? BerthNode.GlobalPosition : Vector3.Zero;
    }

    public sealed class AntennaHook
    {
        public Node3D TopNode { get; init; }
        public TheaterSite Site { get; init; }
        public bool IsValid => TopNode != null && GodotObject.IsInstanceValid(TopNode) && TopNode.IsInsideTree();
        public Vector3 WorldPos => IsValid ? TopNode.GlobalPosition : Vector3.Zero;
    }

    public sealed class NeutralCivilianTarget
    {
        public Node3D Root { get; init; }
        public string Label { get; init; } = "";
        public float RadiusM { get; init; } = 22f;
        public int Landmass { get; init; } = -1;
        public bool Destroyed { get; set; }
        public bool IsValid => Root != null && GodotObject.IsInstanceValid(Root) && Root.IsInsideTree();
        public Vector3 WorldPos => IsValid ? Root.GlobalPosition : Vector3.Zero;
    }

    public const string NeutralCivilianGroup = "NeutralCivilian";

    private static readonly Dictionary<string, PackedScene> _sceneCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<Color, StandardMaterial3D> _flareMaterials = new();
    private static QuadMesh _flareQuad;
    private static ImageTexture _flareTexture;

    private static readonly List<HelipadHook> _helipads = new();
    private static readonly List<VehicleBayHook> _vehicleBays = new();
    private static readonly List<DockBerthHook> _dockBerths = new();
    private static readonly List<AntennaHook> _antennas = new();
    private static readonly List<NeutralCivilianTarget> _neutralCivilians = new();

    /// <summary>Event raised when a registered neutral civilian infrastructure asset is destroyed.</summary>
    public static event Action<NeutralCivilianTarget, Vector3> NeutralCivilianDestroyed;

    static SiteAssetHooks()
    {
        NavalWargame.Weapons.Blasts.Occurred += OnBlastOccurred;
    }

    private static void OnBlastOccurred(NavalWargame.Weapons.Blasts.Blast b)
    {
        if (_neutralCivilians.Count == 0 || b.Ship != null) return;
        float radiusScale = Mathf.Clamp(b.Size, 0.8f, 2.5f);
        HandleBlastOnNeutralCivilians(b.At, radiusScale, reportCollateral: false);
    }

    // -------------------------------------------------------------------------
    // Deterministic FNV-1a Hashing (.NET 8 string.GetHashCode is randomized per process)
    // -------------------------------------------------------------------------

    /// <summary>Process-deterministic 32-bit FNV-1a hash.</summary>
    public static uint StableHash(string value)
    {
        const uint offsetBasis = 2166136261u;
        const uint prime = 16777619u;
        uint hash = offsetBasis;
        if (!string.IsNullOrEmpty(value))
        {
            for (int i = 0; i < value.Length; i++)
            {
                char ch = value[i];
                hash ^= (byte)(ch & 0xFF);
                hash *= prime;
                hash ^= (byte)(ch >> 8);
                hash *= prime;
            }
        }
        return hash;
    }

    /// <summary>Combines a world seed, string key, and salt into a deterministic 64-bit RNG seed.</summary>
    public static ulong MakeSeed(int worldSeed, string key, int salt = 0)
    {
        unchecked
        {
            uint a = StableHash(key) ^ (uint)worldSeed * 0x9E3779B1u;
            uint b = (uint)(worldSeed * 0x85EBCA77 + salt * 0xC2B2AE3Du) ^ (a << 13 | a >> 19);
            ulong z = ((ulong)a << 32) | b;
            z ^= z >> 30;
            z *= 0xBF58476D1CE4E5B9UL;
            z ^= z >> 27;
            z *= 0x94D049BB133111EBUL;
            z ^= z >> 31;
            return z == 0UL ? 1UL : z;
        }
    }

    /// <summary>Creates a seeded <see cref="RandomNumberGenerator"/> that is identical across process runs.</summary>
    public static RandomNumberGenerator MakeRng(int worldSeed, string key, int salt = 0)
        => new() { Seed = MakeSeed(worldSeed, key, salt) };

    // -------------------------------------------------------------------------
    // glTF Caching & Instantiation
    // -------------------------------------------------------------------------

    /// <summary>Loads and caches a <c>.gltf</c> PackedScene if present on disk.</summary>
    public static PackedScene LoadScene(string resPath)
    {
        if (string.IsNullOrEmpty(resPath)) return null;
        if (_sceneCache.TryGetValue(resPath, out PackedScene cached))
            return cached;
        if (!ResourceLoader.Exists(resPath))
            return null;
        var loaded = GD.Load<PackedScene>(resPath);
        if (loaded != null)
            _sceneCache[resPath] = loaded;
        return loaded;
    }

    /// <summary>
    /// Instantiates a glTF scene cleanly, hides <c>Rubble_Base</c>/<c>Ruin_Base</c> by default,
    /// and applies optional far visibility culling on dense props.
    /// </summary>
    public static Node3D InstantiateAsset(string resPath, Vector3 position, Basis? basis = null, float visibilityEndM = 0f)
    {
        var ps = LoadScene(resPath);
        if (ps == null) return null;
        var inst = ps.Instantiate<Node3D>();
        if (inst == null) return null;
        inst.Position = position;
        if (basis.HasValue)
            inst.Basis = basis.Value;
        InitializeDamageVisuals(inst);
        if (visibilityEndM > 0f)
            SetVisibilityRange(inst, visibilityEndM);
        return inst;
    }

    /// <summary>Recursively applies <see cref="GeometryInstance3D.VisibilityRangeEnd"/> to props.</summary>
    public static void SetVisibilityRange(Node root, float endM, float fadeMarginM = 120f)
    {
        if (root == null) return;
        foreach (Node child in WalkDescendants(root))
        {
            if (child is GeometryInstance3D gi)
            {
                gi.VisibilityRangeEnd = endM;
                gi.VisibilityRangeEndMargin = fadeMarginM;
                gi.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
            }
        }
    }

    /// <summary>Computes a Basis whose local <c>-Z</c> aims along horizontal XZ vector <paramref name="forwardXZ"/>.</summary>
    public static Basis BasisFacingNegZ(Vector2 forwardXZ)
    {
        Vector2 dir = forwardXZ.LengthSquared() > 1e-6f ? forwardXZ.Normalized() : new Vector2(0f, -1f);
        return Basis.LookingAt(new Vector3(dir.X, 0f, dir.Y), Vector3.Up);
    }

    /// <summary>Computes a Basis whose local <c>+Z</c> aims along horizontal XZ vector <paramref name="forwardXZ"/>.</summary>
    public static Basis BasisFacingPosZ(Vector2 forwardXZ) => BasisFacingNegZ(-forwardXZ);

    /// <summary>Computes a Basis whose local <c>+X</c> aims along horizontal XZ vector <paramref name="rightXZ"/>.</summary>
    public static Basis BasisFacingPosX(Vector2 rightXZ)
    {
        Vector2 dir = rightXZ.LengthSquared() > 1e-6f ? rightXZ.Normalized() : Vector2.Right;
        // If +X = (dir.X, 0, dir.Y), then -Z = (dir.Y, 0, -dir.X) under right-handed Up=(0,1,0).
        return BasisFacingNegZ(new Vector2(dir.Y, -dir.X));
    }

    // -------------------------------------------------------------------------
    // Damage Swapping (Frag_* -> Rubble_Base / Ruin_Base)
    // -------------------------------------------------------------------------

    /// <summary>Hides all ruin/rubble nodes on an intact asset instance.</summary>
    public static void InitializeDamageVisuals(Node root)
    {
        if (root == null) return;
        foreach (Node child in WalkDescendants(root))
        {
            if (child is Node3D n && IsRuinNodeName(n.Name))
                n.Visible = false;
        }
    }

    /// <summary>
    /// Swaps an intact building/prop to its rubble/ruin state when destroyed.
    /// Falls back cleanly for assets without <c>Rubble_Base</c>/<c>Ruin_Base</c> so partial hulls remain recognizable.
    /// </summary>
    public static void ApplyDestructionVisuals(Node root)
    {
        if (root == null || !GodotObject.IsInstanceValid(root)) return;

        bool hasRuinMesh = false;
        var frags = new List<Node3D>();
        var ruins = new List<Node3D>();

        foreach (Node child in WalkDescendants(root))
        {
            if (child is not Node3D n) continue;
            string name = n.Name.ToString();
            if (IsRuinNodeName(name))
            {
                ruins.Add(n);
                if (HasVisibleMeshDescendantOrSelf(n))
                    hasRuinMesh = true;
            }
            else if (name.StartsWith("Frag_", StringComparison.OrdinalIgnoreCase))
            {
                frags.Add(n);
            }
            else if (name.StartsWith("Beacon_", StringComparison.OrdinalIgnoreCase)
                  || name.StartsWith("Pad_Light_", StringComparison.OrdinalIgnoreCase)
                  || name.StartsWith("Windsock_", StringComparison.OrdinalIgnoreCase)
                  || name.StartsWith("Radar_Rot", StringComparison.OrdinalIgnoreCase)
                  || name.StartsWith("Dish_", StringComparison.OrdinalIgnoreCase)
                  || name.StartsWith("Searchlight_", StringComparison.OrdinalIgnoreCase))
            {
                n.Visible = false;
            }
        }

        foreach (var r in ruins)
            r.Visible = true;

        if (hasRuinMesh)
        {
            foreach (var f in frags)
                f.Visible = false;
        }
        else if (frags.Count > 0)
        {
            // Civilian houses/jetties/revetments lack a dedicated Rubble_Base mesh:
            // hide roofs/boathouses/upper tiers and scorch/settle the surviving lower structure.
            foreach (var f in frags)
            {
                string n = f.Name.ToString();
                if (n.Contains("Roof", StringComparison.OrdinalIgnoreCase)
                 || n.Contains("Boathouse", StringComparison.OrdinalIgnoreCase)
                 || n.Contains("Floor2", StringComparison.OrdinalIgnoreCase))
                {
                    f.Visible = false;
                }
            }
            if (root is Node3D r3)
            {
                r3.Position -= new Vector3(0f, 0.35f, 0f);
                r3.RotateZ(Mathf.DegToRad(3.5f));
            }
        }
        else if (root is Node3D root3)
        {
            // Vessel/prop without Frag_ or Ruin_Base (e.g., moored harbor_tug_small)
            root3.Position -= new Vector3(0f, 0.9f, 0f);
            root3.RotateZ(Mathf.DegToRad(14f));
        }

        foreach (Node child in WalkDescendants(root))
        {
            if (child is IDestructionAwareController ctrl)
                ctrl.OnDestroyed();
        }
    }

    /// <summary>Binds a building instance to its <see cref="TheaterSite"/> damage event cleanly.</summary>
    public static void BindSiteDestruction(Node3D instance, TheaterSite site)
    {
        if (instance == null || site == null) return;
        if (site.IsDestroyed)
        {
            ApplyDestructionVisuals(instance);
            return;
        }

        void OnDamaged(TheaterSite s, float _)
        {
            if (!GodotObject.IsInstanceValid(instance) || !instance.IsInsideTree()) return;
            if (s.IsDestroyed)
                ApplyDestructionVisuals(instance);
        }

        site.Damaged += OnDamaged;
        instance.TreeExiting += () => site.Damaged -= OnDamaged;
    }

    // -------------------------------------------------------------------------
    // Hook Registration & Binding
    // -------------------------------------------------------------------------

    /// <summary>Clears tracked hooks before rebuilding theater visuals.</summary>
    public static void ClearAllHooks()
    {
        _helipads.Clear();
        _vehicleBays.Clear();
        _dockBerths.Clear();
        _antennas.Clear();
        _neutralCivilians.Clear();
    }

    /// <summary>
    /// Scans an instantiated asset for named hook empties (<c>Landing_Spot</c>, <c>Helideck_Spot</c>,
    /// <c>Windsock_Rot</c>, <c>Pad_Light_1..8</c>, <c>Vehicle_Bay</c>, <c>Dock_Berth</c>,
    /// <c>Caisson_Gate_Slide</c>, <c>Antenna_Top</c>, <c>Dish_Train</c>, <c>Radar_Rot</c>, <c>Beacon_Light</c>)
    /// and attaches matching gameplay controllers.
    /// </summary>
    public static void BindAssetHooks(
        Node3D root,
        TheaterSite site,
        ulong phaseSeed,
        Color? beaconColor = null,
        string label = "")
    {
        if (root == null) return;

        Node3D landingSpot = null;
        Node3D windsockRot = null;
        Node3D dockBerth = null;
        Node3D caissonSlide = null;
        Node3D dishTrain = null;
        Node3D dishElev = null;
        Node3D radarRot = null;
        var padLights = new List<Node3D>();
        var beacons = new List<Node3D>();

        foreach (Node child in WalkDescendants(root))
        {
            if (child is not Node3D n) continue;
            string name = n.Name.ToString();

            if (name.Equals("Landing_Spot", StringComparison.OrdinalIgnoreCase)
             || name.Equals("Helideck_Spot", StringComparison.OrdinalIgnoreCase))
            {
                landingSpot = n;
            }
            else if (name.Equals("Windsock_Rot", StringComparison.OrdinalIgnoreCase))
            {
                windsockRot = n;
            }
            else if (name.StartsWith("Pad_Light_", StringComparison.OrdinalIgnoreCase))
            {
                padLights.Add(n);
            }
            else if (name.Equals("Vehicle_Bay", StringComparison.OrdinalIgnoreCase))
            {
                _vehicleBays.Add(new VehicleBayHook { BayNode = n, Site = site });
            }
            else if (name.Equals("Dock_Berth", StringComparison.OrdinalIgnoreCase))
            {
                dockBerth = n;
            }
            else if (name.Equals("Caisson_Gate_Slide", StringComparison.OrdinalIgnoreCase))
            {
                caissonSlide = n;
            }
            else if (name.Equals("Antenna_Top", StringComparison.OrdinalIgnoreCase))
            {
                _antennas.Add(new AntennaHook { TopNode = n, Site = site });
            }
            else if (name.Equals("Dish_Train", StringComparison.OrdinalIgnoreCase))
            {
                dishTrain = n;
            }
            else if (name.Equals("Dish_Elev", StringComparison.OrdinalIgnoreCase))
            {
                dishElev = n;
            }
            else if (name.Equals("Radar_Rot", StringComparison.OrdinalIgnoreCase))
            {
                radarRot = n;
            }
            else if (name.Equals("Beacon_Light", StringComparison.OrdinalIgnoreCase))
            {
                beacons.Add(n);
            }
        }

        if (landingSpot != null)
        {
            _helipads.Add(new HelipadHook
            {
                SpotNode = landingSpot,
                Site = site,
                Label = string.IsNullOrEmpty(label) ? site?.Name ?? "Helipad" : label,
            });
        }

        if (windsockRot != null || padLights.Count > 0)
        {
            var ctrl = new HelipadVisualController
            {
                Name = "HelipadVisualController",
                WindsockRot = windsockRot,
                PadLights = padLights,
                LightColor = new Color(0.25f, 1.0f, 0.45f),
            };
            root.AddChild(ctrl);
        }

        if (dockBerth != null)
        {
            _dockBerths.Add(new DockBerthHook
            {
                BerthNode = dockBerth,
                CaissonSlide = caissonSlide,
                Site = site,
            });
            if (caissonSlide != null && site != null)
            {
                root.AddChild(new DrydockCaissonController
                {
                    Name = "DrydockCaissonController",
                    CaissonSlide = caissonSlide,
                    Site = site,
                });
            }
        }

        if (dishTrain != null || dishElev != null)
        {
            float baseAz = ((phaseSeed % 360UL) / 360f) * Mathf.Tau;
            root.AddChild(new SatcomTrackController
            {
                Name = "SatcomTrackController",
                DishTrain = dishTrain,
                DishElev = dishElev,
                BaseAzimuthRad = baseAz,
            });
        }

        if (radarRot != null)
        {
            root.AddChild(new RadarSpinController
            {
                Name = "RadarSpinController",
                RadarRot = radarRot,
                SpeedRadPerSec = Mathf.DegToRad(26f),
            });
        }

        if (beacons.Count > 0)
        {
            bool addRealLight = label.Contains("lighthouse", StringComparison.OrdinalIgnoreCase);
            float phase = (phaseSeed % 1000UL) * 0.001f;
            root.AddChild(new BeaconStrobeController
            {
                Name = "BeaconStrobeController",
                Beacons = beacons,
                StrobeColor = beaconColor ?? new Color(1.0f, 0.35f, 0.15f),
                PhaseOffset = phase,
                PeriodSec = addRealLight ? 3.2f : 2.1f,
                FlareScale = addRealLight ? 4.2f : 1.75f,
                AttachOmniLight = addRealLight,
            });
        }
    }

    /// <summary>Tags and registers a neutral civilian coastal structure or moored harbor vessel for ROE/collateral tracking.</summary>
    public static void RegisterNeutralCivilian(Node3D root, string label, int landmass = -1, float radiusM = 22f)
    {
        if (root == null) return;
        if (!root.IsInGroup(NeutralCivilianGroup))
            root.AddToGroup(NeutralCivilianGroup);
        _neutralCivilians.Add(new NeutralCivilianTarget
        {
            Root = root,
            Label = label ?? "Civilian Infrastructure",
            Landmass = landmass,
            RadiusM = radiusM,
        });
    }

    /// <summary>Evaluates a blast position in world space and destroys any nearby <c>NeutralCivilian</c> targets.</summary>
    public static void HandleBlastOnNeutralCivilians(Vector3 blastPos, float blastRadiusScale = 1f, bool reportCollateral = false)
    {
        if (_neutralCivilians.Count == 0) return;
        float bonus = Mathf.Clamp(blastRadiusScale, 0.5f, 3f);

        for (int i = _neutralCivilians.Count - 1; i >= 0; i--)
        {
            NeutralCivilianTarget target = _neutralCivilians[i];
            if (!target.IsValid)
            {
                _neutralCivilians.RemoveAt(i);
                continue;
            }
            if (target.Destroyed) continue;

            float effRadius = target.RadiusM * bonus;
            Vector3 p = target.WorldPos;
            float dx = blastPos.X - p.X;
            float dz = blastPos.Z - p.Z;
            if (dx * dx + dz * dz <= effRadius * effRadius && Mathf.Abs(blastPos.Y - p.Y) <= 45f)
            {
                target.Destroyed = true;
                ApplyDestructionVisuals(target.Root);
                if (reportCollateral)
                    NeutralCivilianDestroyed?.Invoke(target, blastPos);
            }
        }
    }

    /// <summary>Returns any registered neutral civilian target within blast radius of <paramref name="worldPos"/> and marks it destroyed.</summary>
    public static List<NeutralCivilianTarget> HitNeutralCiviliansAt(Vector3 worldPos, float radiusScale = 1.5f)
    {
        var hits = new List<NeutralCivilianTarget>();
        if (_neutralCivilians.Count == 0) return hits;
        float scale = Mathf.Clamp(radiusScale, 0.5f, 3f);

        for (int i = _neutralCivilians.Count - 1; i >= 0; i--)
        {
            NeutralCivilianTarget target = _neutralCivilians[i];
            if (!target.IsValid)
            {
                _neutralCivilians.RemoveAt(i);
                continue;
            }
            float effRadius = target.RadiusM * scale;
            Vector3 p = target.WorldPos;
            float dx = worldPos.X - p.X;
            float dz = worldPos.Z - p.Z;
            if (dx * dx + dz * dz <= effRadius * effRadius && Mathf.Abs(worldPos.Y - p.Y) <= 45f)
            {
                if (!target.Destroyed)
                {
                    target.Destroyed = true;
                    ApplyDestructionVisuals(target.Root);
                    NeutralCivilianDestroyed?.Invoke(target, worldPos);
                }
                hits.Add(target);
            }
        }
        return hits;
    }

    public static IReadOnlyList<HelipadHook> GetHelipads(TheaterSite site = null)
        => FilterValid(_helipads, h => h.IsValid && (site == null || h.Site == site));

    public static IReadOnlyList<VehicleBayHook> GetVehicleBays(TheaterSite site = null)
        => FilterValid(_vehicleBays, b => b.IsValid && (site == null || b.Site == site));

    public static IReadOnlyList<DockBerthHook> GetDockBerths(TheaterSite site = null)
        => FilterValid(_dockBerths, d => d.IsValid && (site == null || d.Site == site));

    public static IReadOnlyList<AntennaHook> GetAntennaTops(TheaterSite site = null)
        => FilterValid(_antennas, a => a.IsValid && (site == null || a.Site == site));

    public static IReadOnlyList<NeutralCivilianTarget> GetNeutralCivilians()
        => FilterValid(_neutralCivilians, c => c.IsValid);

    /// <summary>Creates a small unshaded additive billboard flare at a socket node (zero 3D primitive geometry).</summary>
    public static MeshInstance3D CreateLightFlare(Node3D socket, Color color, float sizeM)
    {
        EnsureFlareResources();
        if (!_flareMaterials.TryGetValue(color, out var mat))
        {
            mat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                NoDepthTest = false,
                DisableReceiveShadows = true,
                AlbedoTexture = _flareTexture,
                AlbedoColor = color,
                EmissionEnabled = true,
                Emission = color,
                EmissionEnergyMultiplier = 2.4f,
            };
            _flareMaterials[color] = mat;
        }
        var mi = new MeshInstance3D
        {
            Name = "FlareSprite",
            Mesh = _flareQuad,
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Scale = new Vector3(sizeM, sizeM, sizeM),
            VisibilityRangeEnd = 9000f,
            VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self,
        };
        socket.AddChild(mi);
        return mi;
    }

    // -------------------------------------------------------------------------
    // Internal Helpers & Live Controllers
    // -------------------------------------------------------------------------

    private static bool IsRuinNodeName(string name)
        => name.StartsWith("Rubble_Base", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("Ruin_Base", StringComparison.OrdinalIgnoreCase);

    private static bool HasVisibleMeshDescendantOrSelf(Node n)
    {
        if (n is MeshInstance3D) return true;
        foreach (Node c in n.GetChildren())
        {
            if (HasVisibleMeshDescendantOrSelf(c)) return true;
        }
        return false;
    }

    private static IEnumerable<Node> WalkDescendants(Node root)
    {
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            Node cur = stack.Pop();
            yield return cur;
            int count = cur.GetChildCount();
            for (int i = count - 1; i >= 0; i--)
                stack.Push(cur.GetChild(i));
        }
    }

    private static List<T> FilterValid<T>(List<T> source, Func<T, bool> predicate)
    {
        var list = new List<T>();
        foreach (T item in source)
        {
            if (predicate(item))
                list.Add(item);
        }
        return list;
    }

    private static void EnsureFlareResources()
    {
        if (_flareQuad == null)
            _flareQuad = new QuadMesh { Size = Vector2.One };
        if (_flareTexture == null)
        {
            const int res = 32;
            var img = Image.CreateEmpty(res, res, false, Image.Format.Rgba8);
            float center = (res - 1) * 0.5f;
            float invRadius = 1f / center;
            for (int y = 0; y < res; y++)
            {
                for (int x = 0; x < res; x++)
                {
                    float dx = (x - center) * invRadius;
                    float dy = (y - center) * invRadius;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp(1f - r, 0f, 1f);
                    a *= a * a;
                    img.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            _flareTexture = ImageTexture.CreateFromImage(img);
        }
    }

    public interface IDestructionAwareController
    {
        void OnDestroyed();
    }

    /// <summary>Animates <c>Beacon_Light</c> flares (and lighthouse lantern beam) during night/low visibility.</summary>
    public partial class BeaconStrobeController : Node, IDestructionAwareController
    {
        public List<Node3D> Beacons { get; set; } = new();
        public Color StrobeColor { get; set; } = new Color(1.0f, 0.35f, 0.15f);
        public float PhaseOffset { get; set; }
        public float PeriodSec { get; set; } = 2.2f;
        public float FlareScale { get; set; } = 1.8f;
        public bool AttachOmniLight { get; set; }

        private readonly List<MeshInstance3D> _flares = new();
        private OmniLight3D _omni;
        private float _time;
        private bool _destroyed;

        public override void _Ready()
        {
            foreach (Node3D b in Beacons)
            {
                if (b == null || !IsInstanceValid(b)) continue;
                MeshInstance3D flare = CreateLightFlare(b, StrobeColor, FlareScale);
                flare.Visible = false;
                _flares.Add(flare);

                if (AttachOmniLight && _omni == null)
                {
                    _omni = new OmniLight3D
                    {
                        Name = "BeaconOmni",
                        LightColor = StrobeColor,
                        LightEnergy = 5.5f,
                        OmniRange = 120f,
                        ShadowEnabled = false,
                        Visible = false,
                    };
                    b.AddChild(_omni);
                }
            }
            _time = PhaseOffset * PeriodSec;
        }

        public override void _Process(double delta)
        {
            if (_destroyed) return;
            bool lowLightOrFog = World.Conditions.Light < 0.48f || World.Conditions.Visibility < 6500f;
            if (!lowLightOrFog)
            {
                SetLit(false);
                return;
            }
            _time += (float)delta;
            float phase = (_time / Mathf.Max(0.5f, PeriodSec)) % 1f;
            bool on = phase < 0.28f;
            SetLit(on);
        }

        public void OnDestroyed()
        {
            _destroyed = true;
            SetLit(false);
            SetProcess(false);
        }

        private void SetLit(bool on)
        {
            for (int i = 0; i < _flares.Count; i++)
            {
                if (IsInstanceValid(_flares[i]))
                    _flares[i].Visible = on;
            }
            if (_omni != null && IsInstanceValid(_omni))
                _omni.Visible = on;
        }
    }

    /// <summary>Rotates helipad windsock into the wind direction and toggles perimeter pad lights at night/fog.</summary>
    public partial class HelipadVisualController : Node, IDestructionAwareController
    {
        public Node3D WindsockRot { get; set; }
        public List<Node3D> PadLights { get; set; } = new();
        public Color LightColor { get; set; } = new Color(0.25f, 1.0f, 0.45f);

        private readonly List<MeshInstance3D> _flares = new();
        private bool _destroyed;
        private float _t;

        public override void _Ready()
        {
            foreach (Node3D p in PadLights)
            {
                if (p == null || !IsInstanceValid(p)) continue;
                var flare = CreateLightFlare(p, LightColor, 1.05f);
                flare.Visible = false;
                _flares.Add(flare);
            }
        }

        public override void _Process(double delta)
        {
            if (_destroyed) return;
            _t += (float)delta;

            bool lit = World.Conditions.Light < 0.45f || World.Conditions.Visibility < 6000f;
            for (int i = 0; i < _flares.Count; i++)
            {
                if (IsInstanceValid(_flares[i]))
                    _flares[i].Visible = lit;
            }

            if (WindsockRot != null && IsInstanceValid(WindsockRot) && WindsockRot.GetParent() is Node3D parent)
            {
                Vector2 wDir = Wind.Direction.LengthSquared() > 1e-6f ? Wind.Direction.Normalized() : Vector2.Right;
                Vector3 localDir = parent.GlobalBasis.Inverse() * new Vector3(wDir.X, 0f, wDir.Y);
                float baseYaw = Mathf.Atan2(-localDir.Z, localDir.X);
                float flutterAmp = Mathf.Lerp(0.02f, 0.14f, Mathf.Clamp(Wind.Speed / 18f, 0f, 1f));
                float yaw = baseYaw + Mathf.Sin(_t * (2.5f + Wind.Speed * 0.25f)) * flutterAmp;
                float droop = Mathf.Lerp(-0.35f, 0.0f, Mathf.Clamp(Wind.Speed / 10f, 0f, 1f));
                WindsockRot.Rotation = new Vector3(0f, yaw, droop);
            }
        }

        public void OnDestroyed()
        {
            _destroyed = true;
            for (int i = 0; i < _flares.Count; i++)
            {
                if (IsInstanceValid(_flares[i]))
                    _flares[i].Visible = false;
            }
            SetProcess(false);
        }
    }

    /// <summary>Spins ATC tower surveillance radar bar continuously until destroyed.</summary>
    public partial class RadarSpinController : Node, IDestructionAwareController
    {
        public Node3D RadarRot { get; set; }
        public float SpeedRadPerSec { get; set; } = Mathf.DegToRad(26f);
        private bool _destroyed;

        public override void _Process(double delta)
        {
            if (_destroyed || RadarRot == null || !IsInstanceValid(RadarRot)) return;
            RadarRot.RotateY(SpeedRadPerSec * (float)delta);
        }

        public void OnDestroyed()
        {
            _destroyed = true;
            SetProcess(false);
        }
    }

    /// <summary>Slowly tracks orbital geometry on ISO SATCOM terminals within gimbal elevation limits.</summary>
    public partial class SatcomTrackController : Node, IDestructionAwareController
    {
        public Node3D DishTrain { get; set; }
        public Node3D DishElev { get; set; }
        public float BaseAzimuthRad { get; set; }
        private float _t;
        private bool _destroyed;

        public override void _Process(double delta)
        {
            if (_destroyed) return;
            _t += (float)delta;
            if (DishTrain != null && IsInstanceValid(DishTrain))
                DishTrain.Rotation = new Vector3(0f, BaseAzimuthRad + Mathf.Sin(_t * 0.11f) * 0.45f, 0f);
            if (DishElev != null && IsInstanceValid(DishElev))
            {
                float elevDeg = 38f + Mathf.Sin(_t * 0.07f) * 14f;
                DishElev.Rotation = new Vector3(Mathf.DegToRad(Mathf.Clamp(elevDeg, 5f, 85f)), 0f, 0f);
            }
        }

        public void OnDestroyed()
        {
            _destroyed = true;
            SetProcess(false);
        }
    }

    /// <summary>Slides graving drydock caisson gate sideways when a repair slot is active on its shipyard site.</summary>
    public partial class DrydockCaissonController : Node, IDestructionAwareController
    {
        public Node3D CaissonSlide { get; set; }
        public TheaterSite Site { get; set; }

        private Vector3 _closedPos;
        private float _openAmount;
        private bool _destroyed;

        public override void _Ready()
        {
            if (CaissonSlide != null)
                _closedPos = CaissonSlide.Position;
        }

        public override void _Process(double delta)
        {
            if (_destroyed || CaissonSlide == null || !IsInstanceValid(CaissonSlide)) return;
            bool activeRepair = TheaterSiteRegistry.Current != null && Site != null && TheaterSiteRegistry.Current.ActiveRepairCount(Site) > 0;
            float target = activeRepair ? 1f : 0f;
            _openAmount = Mathf.MoveToward(_openAmount, target, (float)delta * 0.35f);
            CaissonSlide.Position = _closedPos + new Vector3(-24f * _openAmount, 0f, 0f);
        }

        public void OnDestroyed()
        {
            _destroyed = true;
            SetProcess(false);
        }
    }

    /// <summary>Applies gentle sea-state heave/roll to floating buoys, fuel barges, harbor tugs, and life rafts.</summary>
    public partial class WaterHeaveController : Node, IDestructionAwareController
    {
        public float BaseY { get; set; }
        public float HeaveAmplitude { get; set; } = 0.18f;
        public float TiltDeg { get; set; } = 2.4f;
        public float Phase { get; set; }

        private Basis _baseBasis = Basis.Identity;
        private float _t;
        private bool _destroyed;

        public override void _Ready()
        {
            if (GetParent() is Node3D p)
            {
                BaseY = p.Position.Y;
                _baseBasis = p.Basis;
            }
            _t = Phase;
        }

        public override void _Process(double delta)
        {
            if (_destroyed || GetParent() is not Node3D p) return;
            _t += (float)delta;
            float seaScale = Mathf.Clamp(0.55f + World.Conditions.SeaState * 0.22f, 0.45f, 1.8f);
            float h = Mathf.Sin(_t * 1.15f) * HeaveAmplitude * seaScale;
            float roll = Mathf.DegToRad(Mathf.Sin(_t * 1.45f + 0.7f) * TiltDeg * seaScale);
            float pitch = Mathf.DegToRad(Mathf.Cos(_t * 0.95f) * (TiltDeg * 0.6f) * seaScale);

            p.Position = new Vector3(p.Position.X, BaseY + h, p.Position.Z);
            p.Basis = _baseBasis * Basis.FromEuler(new Vector3(pitch, 0f, roll));
        }

        public void OnDestroyed()
        {
            _destroyed = true;
            SetProcess(false);
        }
    }
}
