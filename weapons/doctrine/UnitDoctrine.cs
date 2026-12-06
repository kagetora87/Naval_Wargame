using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Weapons.Ciws;
using NavalWargame.Weapons.Decoys;
using NavalWargame.Weapons.Ew;
using NavalWargame.Weapons.Gun;
using NavalWargame.Weapons.Nulka;
using NavalWargame.Weapons.Sm6;

namespace NavalWargame.Weapons.Doctrine;

/// <summary>Defensive weapon/countermeasure systems that can be placed on a unit's engagement timeline.</summary>
public enum WeaponSystemKind
{
    Sm6,
    SeaRam,
    Ciws,
    Chaff,
    Aecm,
    Nulka,
    NavalGun,
}

/// <summary>Hard-kill salvo firing doctrine (Aegis / USN firing sequences).</summary>
public enum SalvoPolicy
{
    ShootLookShoot,           // S-L-S (1, wait, 1)
    ShootLookShootShoot,      // S-L-S-S (1, wait, 2)
    ShootShootLookShoot,      // S-S-L-S (2, wait, 1)
    ShootShootLookShootShoot, // S-S-L-S-S (2, wait, 2)
    ShootShootShoot,          // S-S-S (3-round saturation salvo, high-priority/supersonic)
    HoldFire,                 // Weapons Tight — hold hard-kill
}

/// <summary>EMCON policy for Custom ARH (Active Radar / Anti-Radiation) threats.</summary>
public enum ArhEmconPolicy
{
    None,
    SilenceSearchRadars, // EMCON Alpha: silence vulnerable air/surface search radars inside trigger range
    FullRadarSilence,    // EMCON Delta: silence ALL ship radars inside trigger range (rely on Link 16 / FLIR)
}

/// <summary>A single weapon/countermeasure trigger placed at a specific range (nm) on a threat timeline.</summary>
public sealed class TimelineTrigger
{
    public WeaponSystemKind Weapon { get; set; }
    public float RangeNm { get; set; }

    public TimelineTrigger() { }
    public TimelineTrigger(WeaponSystemKind weapon, float rangeNm)
    {
        Weapon = weapon;
        RangeNm = Mathf.Clamp(rangeNm, 0.1f, 120f);
    }

    public TimelineTrigger Clone() => new(Weapon, RangeNm);
}

/// <summary>Per-threat engagement timeline, salvo policy, and (for Custom ARH threats) EMCON policy.</summary>
public sealed class ThreatDoctrineRule
{
    public readonly List<TimelineTrigger> Triggers = new();
    public SalvoPolicy Salvo { get; set; } = SalvoPolicy.ShootShootLookShoot;
    public ArhEmconPolicy EmconPolicy { get; set; } = ArhEmconPolicy.None;
    public float EmconRangeNm { get; set; } = 15f;

    public ThreatDoctrineRule Clone()
    {
        var copy = new ThreatDoctrineRule
        {
            Salvo = Salvo,
            EmconPolicy = EmconPolicy,
            EmconRangeNm = EmconRangeNm,
        };
        foreach (var t in Triggers) copy.Triggers.Add(t.Clone());
        return copy;
    }

    public void SortTriggers() => Triggers.Sort((a, b) => b.RangeNm.CompareTo(a.RangeNm));

    /// <summary>Returns the maximum trigger range (nm) configured for a given weapon system, or -1 if none.</summary>
    public float MaxTriggerRangeNm(WeaponSystemKind kind)
    {
        float best = -1f;
        foreach (var t in Triggers)
            if (t.Weapon == kind && t.RangeNm > best) best = t.RangeNm;
        return best;
    }

    public bool HasWeapon(WeaponSystemKind kind)
    {
        foreach (var t in Triggers)
            if (t.Weapon == kind) return true;
        return false;
    }
}

/// <summary>Named unit-level self-defense doctrine preset selectable from the Unit Card.</summary>
public sealed class DoctrinePreset
{
    public string Name { get; set; } = "Standard AAW";
    public readonly Dictionary<ThreatCategory, ThreatDoctrineRule> CategoryRules = new();
    /// <summary>Custom threat-specific rules keyed by <see cref="ThreatProfile.Id"/>.</summary>
    public readonly Dictionary<string, ThreatDoctrineRule> CustomRules = new(StringComparer.OrdinalIgnoreCase);

    public ThreatDoctrineRule GetCategoryRule(ThreatCategory cat)
    {
        if (!CategoryRules.TryGetValue(cat, out var rule))
        {
            rule = new ThreatDoctrineRule();
            CategoryRules[cat] = rule;
        }
        return rule;
    }

    public ThreatDoctrineRule GetOrCreateCustomRule(string threatId, bool clearIfNew = true)
    {
        if (string.IsNullOrEmpty(threatId)) return GetCategoryRule(ThreatCategory.Subsonic);
        if (!CustomRules.TryGetValue(threatId, out var rule))
        {
            rule = new ThreatDoctrineRule
            {
                Salvo = SalvoPolicy.ShootShootLookShoot,
                EmconPolicy = ArhEmconPolicy.None,
                EmconRangeNm = 15f,
            };
            if (!clearIfNew)
                rule.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Chaff, 4f));
            CustomRules[threatId] = rule;
        }
        return rule;
    }
}

/// <summary>Fitted defensive system metadata for a specific ship.</summary>
public readonly record struct FittedDefenceSystem(
    WeaponSystemKind Kind,
    string Label,
    string ShortTag,
    float MaxRangeNm,
    bool Fitted,
    Color BadgeColor);

/// <summary>
/// Per-ship Unit-Level Self-Defense Doctrine Controller.
/// Attached to each ship via <see cref="For(Ship)"/>. Governs SM-6, SeaRAM, CIWS, Chaff, AECM, and ARH EMCON.
/// </summary>
public partial class ShipDoctrineController : Node
{
    public Ship Ship { get; set; }
    public readonly List<DoctrinePreset> Presets = new();
    public int ActivePresetIndex { get; set; } = 0;
    /// <summary>When true, all ship self-defense systems follow the active doctrine preset's timeline &amp; salvo rules.</summary>
    public bool DoctrineActive { get; set; } = true;

    /// <summary>True when an incoming ARH threat has triggered EMCON radar silence on this ship.</summary>
    public bool EmconSilencedNow { get; private set; }
    public ArhEmconPolicy ActiveEmconState { get; private set; } = ArhEmconPolicy.None;
    public string ActiveEmconThreatName { get; private set; } = "";
    /// <summary>True while an active threat is within the doctrine timeline's AECM jammer trigger range.</summary>
    public bool AecmTriggeredNow { get; private set; }

    public event Action DoctrineChanged;

    public DoctrinePreset ActivePreset =>
        Presets.Count > 0 ? Presets[Mathf.Clamp(ActivePresetIndex, 0, Presets.Count - 1)] : null;

    /// <summary>Read-only lookup for an existing <see cref="ShipDoctrineController"/> on <paramref name="ship"/>.</summary>
    public static ShipDoctrineController Find(Ship ship)
    {
        if (ship == null || !IsInstanceValid(ship)) return null;
        int count = ship.GetChildCount();
        for (int i = 0; i < count; i++)
            if (ship.GetChild(i) is ShipDoctrineController dc) return dc;
        return null;
    }

    public static ShipDoctrineController For(Ship ship)
    {
        if (ship == null || !IsInstanceValid(ship)) return null;
        if (Find(ship) is { } existing) return existing;
        var created = new ShipDoctrineController { Ship = ship, Name = "UnitDoctrine" };
        ship.AddChild(created);
        return created;
    }

    public override void _Ready()
    {
        if (Ship == null) Ship = GetParent() as Ship;
        if (Presets.Count == 0)
            BuildDefaultPresets();
    }

    public void NotifyChanged() => DoctrineChanged?.Invoke();

    public void SetActivePreset(int index)
    {
        if (Presets.Count == 0) return;
        ActivePresetIndex = Mathf.Clamp(index, 0, Presets.Count - 1);
        NotifyChanged();
    }

    public void SetDoctrineActive(bool active)
    {
        DoctrineActive = active;
        if (!active)
        {
            EmconSilencedNow = false;
            ActiveEmconState = ArhEmconPolicy.None;
            ActiveEmconThreatName = "";
            AecmTriggeredNow = false;
        }
        NotifyChanged();
    }

    // ========================================================================= FITTED HARDWARE DISCOVERY
    public bool HasSm6 => FindSystemForShip<Sm6VlsLauncher>(l => l.Ship == Ship) != null;
    public bool HasSeaRam => FindSystemForShip<PointDefenceLauncher>(l => l.Ship == Ship) != null;
    public bool HasCiws => FindSystemForShip<CiwsMount>(l => l.Ship == Ship) != null;
    public bool HasChaff => FindSystemForShip<ChaffLauncher>(l => l.Ship == Ship) != null;
    public bool HasAecm => FindJammerForShip() != null;
    public bool HasNulka => FindSystemForShip<NulkaLauncher>(l => l.Ship == Ship) != null;
    public bool HasNavalGun => FindSystemForShip<NavalGun>(g => g.Ship == Ship) != null;

    private T FindSystemForShip<T>(Func<T, bool> predicate) where T : Node
    {
        if (Ship == null || !IsInstanceValid(Ship)) return null;
        // 1. Fast path: direct child of Ship
        foreach (Node ch in Ship.GetChildren())
            if (ch is T typed && predicate(typed)) return typed;
        // 2. Scene-tree path: launchers parented to World (e.g. OceanTest's SeaRAM / ChaffLauncher)
        Node root = Ship.GetParent() ?? GetTree()?.CurrentScene ?? GetTree()?.Root;
        if (root != null)
        {
            foreach (Node ch in root.GetChildren())
                if (ch is T typed && predicate(typed)) return typed;
        }
        return null;
    }

    private Jammer FindJammerForShip()
    {
        if (Ship == null || !IsInstanceValid(Ship)) return null;
        foreach (var j in Jammer.All)
            if (GodotObject.IsInstanceValid(j) && j.Ship == Ship) return j;
        return FindSystemForShip<Jammer>(j => j.Ship == Ship);
    }

    public List<FittedDefenceSystem> GetFittedSystems()
    {
        var list = new List<FittedDefenceSystem>();
        if (HasSm6)
            list.Add(new FittedDefenceSystem(WeaponSystemKind.Sm6, "SM-6 Standard ERAM", "SM-6", 120f, true, new Color(0.32f, 0.78f, 1.0f)));
        if (HasSeaRam)
            list.Add(new FittedDefenceSystem(WeaponSystemKind.SeaRam, "SeaRAM (RIM-116)", "SEARAM", 2.7f, true, new Color(0.35f, 0.92f, 0.62f)));
        if (HasCiws)
            list.Add(new FittedDefenceSystem(WeaponSystemKind.Ciws, "Mk 15 Phalanx CIWS", "CIWS", 1.0f, true, new Color(1.0f, 0.56f, 0.25f)));
        if (HasChaff)
            list.Add(new FittedDefenceSystem(WeaponSystemKind.Chaff, "Mk 36 SRBOC Chaff", "CHAFF", 5.0f, true, new Color(0.95f, 0.84f, 0.35f)));
        if (HasAecm)
            list.Add(new FittedDefenceSystem(WeaponSystemKind.Aecm, "AN/SLQ-32 AECM Jammer", "AECM", 15.0f, true, new Color(0.76f, 0.48f, 1.0f)));
        if (HasNavalGun)
            list.Add(new FittedDefenceSystem(WeaponSystemKind.NavalGun, "57mm / 5\" Naval Gun", "GUN", 7.0f, true, new Color(0.86f, 0.72f, 0.42f)));
        if (HasNulka)
            list.Add(new FittedDefenceSystem(WeaponSystemKind.Nulka, "Mk 53 Nulka Active Decoy", "NULKA", 6.5f, true, new Color(0.96f, 0.72f, 0.28f)));
        return list;
    }

    public static Color WeaponColor(WeaponSystemKind kind) => kind switch
    {
        WeaponSystemKind.Sm6 => new Color(0.32f, 0.78f, 1.0f),
        WeaponSystemKind.SeaRam => new Color(0.35f, 0.92f, 0.62f),
        WeaponSystemKind.Ciws => new Color(1.0f, 0.56f, 0.25f),
        WeaponSystemKind.Chaff => new Color(0.95f, 0.84f, 0.35f),
        WeaponSystemKind.Aecm => new Color(0.76f, 0.48f, 1.0f),
        WeaponSystemKind.Nulka => new Color(0.96f, 0.72f, 0.28f),
        WeaponSystemKind.NavalGun => new Color(0.86f, 0.72f, 0.42f),
        _ => Colors.White,
    };

    public static string WeaponShortName(WeaponSystemKind kind) => kind switch
    {
        WeaponSystemKind.Sm6 => "SM-6",
        WeaponSystemKind.SeaRam => "SEARAM",
        WeaponSystemKind.Ciws => "CIWS",
        WeaponSystemKind.Chaff => "CHAFF",
        WeaponSystemKind.Aecm => "AECM",
        WeaponSystemKind.Nulka => "NULKA",
        WeaponSystemKind.NavalGun => "GUN",
        _ => kind.ToString(),
    };

    public static string SalvoLabel(SalvoPolicy p) => p switch
    {
        SalvoPolicy.ShootLookShoot => "Shoot-Look-Shoot (S-L-S)",
        SalvoPolicy.ShootLookShootShoot => "Shoot-Look-Shoot-Shoot (S-L-S-S)",
        SalvoPolicy.ShootShootLookShoot => "Shoot-Shoot-Look-Shoot (S-S-L-S)",
        SalvoPolicy.ShootShootLookShootShoot => "Shoot-Shoot-Look-Shoot-Shoot (S-S-L-S-S)",
        SalvoPolicy.ShootShootShoot => "Shoot-Shoot-Shoot (S-S-S Saturation)",
        SalvoPolicy.HoldFire => "Hold Fire (Weapons Tight)",
        _ => p.ToString(),
    };

    public static string EmconLabel(ArhEmconPolicy p) => p switch
    {
        ArhEmconPolicy.None => "None (Radars Radiating)",
        ArhEmconPolicy.SilenceSearchRadars => "EMCON Alpha (Silence Search Radars)",
        ArhEmconPolicy.FullRadarSilence => "EMCON Delta (Full Radar Silence)",
        _ => p.ToString(),
    };

    // ========================================================================= DEFAULT PRESETS
    public void BuildDefaultPresets()
    {
        Presets.Clear();
        bool sm6 = HasSm6, ram = HasSeaRam, ciws = HasCiws, chaff = HasChaff, aecm = HasAecm, nulka = HasNulka, gun = HasNavalGun;

        // 1. Standard AAW Doctrine
        var std = new DoctrinePreset { Name = "Standard AAW" };
        {
            var sub = std.GetCategoryRule(ThreatCategory.Subsonic);
            sub.Salvo = SalvoPolicy.ShootLookShootShoot;
            if (sm6) sub.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Sm6, 45f));
            if (aecm) sub.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Aecm, 12f));
            if (nulka) sub.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Nulka, 4.5f));
            if (chaff) sub.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Chaff, 3.0f));
            if (ram) sub.Triggers.Add(new TimelineTrigger(WeaponSystemKind.SeaRam, 2.5f));
            if (ciws) sub.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Ciws, 1.0f));
            sub.SortTriggers();

            var sup = std.GetCategoryRule(ThreatCategory.Supersonic);
            sup.Salvo = SalvoPolicy.ShootShootLookShoot;
            if (sm6) sup.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Sm6, 80f));
            if (aecm) sup.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Aecm, 15f));
            if (nulka) sup.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Nulka, 6.5f));
            if (chaff) sup.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Chaff, 5.0f));
            if (ram) sup.Triggers.Add(new TimelineTrigger(WeaponSystemKind.SeaRam, 2.7f));
            if (ciws) sup.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Ciws, 1.0f));
            sup.SortTriggers();

            var hi = std.GetCategoryRule(ThreatCategory.HighDiver);
            hi.Salvo = SalvoPolicy.ShootShootLookShootShoot;
            if (sm6) hi.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Sm6, 110f));
            if (aecm) hi.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Aecm, 15f));
            if (nulka) hi.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Nulka, 6.5f));
            if (chaff) hi.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Chaff, 5.0f));
            if (ram) hi.Triggers.Add(new TimelineTrigger(WeaponSystemKind.SeaRam, 2.7f));
            if (ciws) hi.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Ciws, 1.0f));
            hi.SortTriggers();

            // Threat-Cost WTA: route slow OWA drones / discriminated decoys to Gun, SeaRAM, CIWS (hold SM-6!)
            var drone = std.GetCategoryRule(ThreatCategory.DroneOrDecoy);
            drone.Salvo = SalvoPolicy.ShootLookShoot;
            if (gun) drone.Triggers.Add(new TimelineTrigger(WeaponSystemKind.NavalGun, 5.0f));
            if (ram) drone.Triggers.Add(new TimelineTrigger(WeaponSystemKind.SeaRam, 2.5f));
            if (ciws) drone.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Ciws, 1.0f));
            drone.SortTriggers();
        }
        Presets.Add(std);

        // 2. High-Threat Saturation Defense
        var sat = new DoctrinePreset { Name = "High-Threat Saturation" };
        {
            var sub = sat.GetCategoryRule(ThreatCategory.Subsonic);
            sub.Salvo = SalvoPolicy.ShootShootLookShoot;
            if (sm6) sub.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Sm6, 75f));
            if (aecm) sub.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Aecm, 15f));
            if (nulka) sub.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Nulka, 5.0f));
            if (chaff) sub.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Chaff, 4.0f));
            if (ram) sub.Triggers.Add(new TimelineTrigger(WeaponSystemKind.SeaRam, 2.7f));
            if (ciws) sub.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Ciws, 1.0f));
            sub.SortTriggers();

            var sup = sat.GetCategoryRule(ThreatCategory.Supersonic);
            sup.Salvo = SalvoPolicy.ShootShootLookShootShoot;
            if (sm6) sup.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Sm6, 110f));
            if (aecm) sup.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Aecm, 15f));
            if (nulka) sup.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Nulka, 6.5f));
            if (chaff) sup.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Chaff, 5.0f));
            if (ram) sup.Triggers.Add(new TimelineTrigger(WeaponSystemKind.SeaRam, 2.7f));
            if (ciws) sup.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Ciws, 1.0f));
            sup.SortTriggers();

            var hi = sat.GetCategoryRule(ThreatCategory.HighDiver);
            hi.Salvo = SalvoPolicy.ShootShootShoot;
            if (sm6) hi.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Sm6, 120f));
            if (aecm) hi.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Aecm, 15f));
            if (nulka) hi.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Nulka, 6.5f));
            if (chaff) hi.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Chaff, 5.0f));
            if (ram) hi.Triggers.Add(new TimelineTrigger(WeaponSystemKind.SeaRam, 2.7f));
            if (ciws) hi.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Ciws, 1.0f));
            hi.SortTriggers();

            var drone = sat.GetCategoryRule(ThreatCategory.DroneOrDecoy);
            drone.Salvo = SalvoPolicy.ShootLookShoot;
            if (gun) drone.Triggers.Add(new TimelineTrigger(WeaponSystemKind.NavalGun, 5.5f));
            if (ram) drone.Triggers.Add(new TimelineTrigger(WeaponSystemKind.SeaRam, 2.7f));
            if (ciws) drone.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Ciws, 1.0f));
            drone.SortTriggers();
        }
        Presets.Add(sat);

        // 3. Conservative / Ammo Saver
        var cons = new DoctrinePreset { Name = "Ammo Conservation" };
        {
            var sub = cons.GetCategoryRule(ThreatCategory.Subsonic);
            sub.Salvo = SalvoPolicy.ShootLookShoot;
            if (sm6) sub.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Sm6, 25f));
            if (nulka) sub.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Nulka, 4.0f));
            if (chaff) sub.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Chaff, 3.0f));
            if (ram) sub.Triggers.Add(new TimelineTrigger(WeaponSystemKind.SeaRam, 2.2f));
            if (ciws) sub.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Ciws, 0.9f));
            sub.SortTriggers();

            var sup = cons.GetCategoryRule(ThreatCategory.Supersonic);
            sup.Salvo = SalvoPolicy.ShootLookShootShoot;
            if (sm6) sup.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Sm6, 55f));
            if (nulka) sup.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Nulka, 5.5f));
            if (chaff) sup.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Chaff, 4.5f));
            if (ram) sup.Triggers.Add(new TimelineTrigger(WeaponSystemKind.SeaRam, 2.5f));
            if (ciws) sup.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Ciws, 1.0f));
            sup.SortTriggers();

            var hi = cons.GetCategoryRule(ThreatCategory.HighDiver);
            hi.Salvo = SalvoPolicy.ShootShootLookShoot;
            if (sm6) hi.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Sm6, 90f));
            if (nulka) hi.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Nulka, 5.5f));
            if (chaff) hi.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Chaff, 5.0f));
            if (ciws) hi.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Ciws, 1.0f));
            hi.SortTriggers();

            var drone = cons.GetCategoryRule(ThreatCategory.DroneOrDecoy);
            drone.Salvo = SalvoPolicy.ShootLookShoot;
            if (gun) drone.Triggers.Add(new TimelineTrigger(WeaponSystemKind.NavalGun, 4.5f));
            if (ram) drone.Triggers.Add(new TimelineTrigger(WeaponSystemKind.SeaRam, 2.0f));
            if (ciws) drone.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Ciws, 0.9f));
            drone.SortTriggers();
        }
        Presets.Add(cons);
    }

    // ========================================================================= LIVE RUNTIME EVALUATION
    public override void _Process(double delta)
    {
        if (Ship == null || !IsInstanceValid(Ship) || Ship.Sunk || !DoctrineActive)
        {
            EmconSilencedNow = false;
            ActiveEmconState = ArhEmconPolicy.None;
            ActiveEmconThreatName = "";
            AecmTriggeredNow = false;
            return;
        }
        EvaluateEmconAndAecm();
    }

    /// <summary>Resolves the active doctrine rule for a live threat: custom threat rule first, else category rule.</summary>
    public ThreatDoctrineRule ResolveRuleFor(IThreat threat, float speedMps, float altitudeM, float vertVelMps)
    {
        var preset = ActivePreset;
        if (preset == null) return null;

        var profile = ThreatLibrary.MatchLiveThreat(threat, speedMps, altitudeM);
        if (profile != null && preset.CustomRules.TryGetValue(profile.Id, out var customRule))
            return customRule;

        bool discriminatedDecoy = threat is DecoyDrone dd && dd.IsDiscriminatedBy(Ship);
        var cat = ThreatLibrary.ClassifyCategory(speedMps, altitudeM, vertVelMps, discriminatedDecoy);
        return preset.GetCategoryRule(cat);
    }

    /// <summary>
    /// Evaluates whether a ship's self-defense system is authorized to fire at <paramref name="threat"/>
    /// at <paramref name="rangeMeters"/> under the active unit doctrine, returning the ordered salvo size.
    /// </summary>
    public bool EvaluateHardKill(
        WeaponSystemKind kind,
        IThreat threat,
        float rangeMeters,
        int committed,
        int resolved,
        out int salvoRounds)
    {
        salvoRounds = 0;
        if (!DoctrineActive || ActivePreset == null || threat == null || !threat.ThreatAlive)
            return false;

        Vector3 vel = threat.ThreatVelocity;
        var rule = ResolveRuleFor(threat, vel.Length(), threat.ThreatPosition.Y, vel.Y);
        if (rule == null || rule.Salvo == SalvoPolicy.HoldFire) return false;

        float triggerNm = rule.MaxTriggerRangeNm(kind);
        if (triggerNm <= 0f) return false;

        float rangeNm = rangeMeters / ThreatLibrary.MetersPerNm;
        if (rangeNm > triggerNm) return false;

        // Salvo policy state machine (Shoot-Look-Shoot variants)
        if (committed > 0) return false; // still looking / waiting for salvo in flight to resolve

        salvoRounds = ComputeSalvoRounds(rule.Salvo, resolved);
        return salvoRounds > 0;
    }

    /// <summary>Checks whether CIWS or a soft-kill countermeasure (Chaff/AECM) is authorized at this range.</summary>
    public bool EvaluateTriggerRange(WeaponSystemKind kind, IThreat threat, float rangeMeters, out float triggerRangeMeters)
    {
        triggerRangeMeters = 0f;
        if (!DoctrineActive || ActivePreset == null || threat == null || !threat.ThreatAlive)
            return false;

        Vector3 vel = threat.ThreatVelocity;
        var rule = ResolveRuleFor(threat, vel.Length(), threat.ThreatPosition.Y, vel.Y);
        if (rule == null) return false;

        float triggerNm = rule.MaxTriggerRangeNm(kind);
        if (triggerNm <= 0f) return false;

        triggerRangeMeters = triggerNm * ThreatLibrary.MetersPerNm;
        return rangeMeters <= triggerRangeMeters;
    }

    /// <summary>
    /// Hard-Kill / Soft-Kill deconfliction check: returns <c>true</c> when
    /// <see cref="CountermeasureRules.EnforceHardSoftFratricide"/> is active and a friendly hard-kill
    /// interceptor (SM-6 / SeaRAM) is currently in its terminal window against <paramref name="track"/>,
    /// so well-configured doctrine timelines hold chaff launches during active terminal guidance.
    /// </summary>
    public bool SoftKillInhibitedByHardKill(Track track)
    {
        if (track == null || !track.Alive) return false;
        var cm = CountermeasureRules.Load();
        if (!cm.EnforceHardSoftFratricide) return false;
        if (track.Committed <= 0) return false;
        return track.TimeToGo <= cm.HardKillTerminalWindowSec;
    }

    /// <summary>Overload taking an <see cref="IThreat"/> directly (checks this ship's <see cref="ThreatPicture"/>).</summary>
    public bool SoftKillInhibitedByHardKill(IThreat threat)
    {
        if (threat == null || Ship == null || !IsInstanceValid(Ship)) return false;
        var pic = Ship.GetNodeOrNull<ThreatPicture>("ThreatPicture");
        if (pic == null) return false;
        foreach (Track tr in pic.Tracks)
            if (tr.Threat == threat) return SoftKillInhibitedByHardKill(tr);
        return false;
    }

    public static int ComputeSalvoRounds(SalvoPolicy policy, int resolvedSoFar)
    {
        bool firstVolley = resolvedSoFar == 0;
        return policy switch
        {
            SalvoPolicy.ShootLookShoot => 1,
            SalvoPolicy.ShootLookShootShoot => firstVolley ? 1 : 2,
            SalvoPolicy.ShootShootLookShoot => firstVolley ? 2 : 1,
            SalvoPolicy.ShootShootLookShootShoot => 2,
            SalvoPolicy.ShootShootShoot => 3,
            SalvoPolicy.HoldFire => 0,
            _ => 1,
        };
    }

    private void EvaluateEmconAndAecm()
    {
        var prevEmcon = ActiveEmconState;
        bool prevAecm = AecmTriggeredNow;
        EmconSilencedNow = false;
        ActiveEmconState = ArhEmconPolicy.None;
        ActiveEmconThreatName = "";
        AecmTriggeredNow = false;

        var preset = ActivePreset;
        if (preset == null) return;

        bool wantAecm = false;
        Vector3 ownPos = Ship.GlobalPosition;

        foreach (var th in ThreatPicture.InFlight)
        {
            if (th == null || !th.ThreatAlive) continue;
            if (th.ThreatSide >= 0 && th.ThreatSide == Ship.Side && th.ThreatTarget != Ship) continue;
            if (th.ThreatLauncher == Ship) continue;

            float rangeM = (th.ThreatPosition - ownPos).Length();
            float rangeNm = rangeM / ThreatLibrary.MetersPerNm;
            if (rangeNm > 125f) continue;

            // Only react to threats closing on us or targeting us
            Vector3 toUs = (ownPos - th.ThreatPosition).Normalized();
            if (th.ThreatTarget != Ship && th.ThreatVelocity.Dot(toUs) < 40f) continue;

            Vector3 vel = th.ThreatVelocity;
            var profile = ThreatLibrary.MatchLiveThreat(th, vel.Length(), th.ThreatPosition.Y);
            ThreatDoctrineRule rule = null;

            if (profile != null && preset.CustomRules.TryGetValue(profile.Id, out var customRule))
            {
                rule = customRule;
                // ARH EMCON check (Custom ARH threats only!)
                if (profile.IsArh && customRule.EmconPolicy != ArhEmconPolicy.None && rangeNm <= customRule.EmconRangeNm)
                {
                    if ((int)customRule.EmconPolicy > (int)ActiveEmconState)
                    {
                        ActiveEmconState = customRule.EmconPolicy;
                        ActiveEmconThreatName = profile.Name;
                        EmconSilencedNow = true;
                    }
                }
            }
            else
            {
                var cat = ThreatLibrary.ClassifyCategory(vel.Length(), th.ThreatPosition.Y, vel.Y);
                rule = preset.GetCategoryRule(cat);
            }

            if (rule != null)
            {
                float aecmNm = rule.MaxTriggerRangeNm(WeaponSystemKind.Aecm);
                if (aecmNm > 0f && rangeNm <= aecmNm)
                    wantAecm = true;
            }
        }

        AecmTriggeredNow = wantAecm;
        if (prevEmcon != ActiveEmconState || prevAecm != AecmTriggeredNow)
            Sensors.Emcon.EmitterRegistry.Invalidate();
        // Toggle ship's fitted AECM jammer automatically if AECM is on the doctrine timeline
        var jammer = FindJammerForShip();
        if (jammer != null)
        {
            bool anyAecmRule = preset.CategoryRules.Values.Any(r => r.HasWeapon(WeaponSystemKind.Aecm))
                || preset.CustomRules.Values.Any(r => r.HasWeapon(WeaponSystemKind.Aecm));
            if (anyAecmRule)
                jammer.Active = wantAecm;
        }
    }
}
