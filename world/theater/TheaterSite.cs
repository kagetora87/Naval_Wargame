using System;
using Godot;
using NavalWargame.Ships.Logistics;

namespace NavalWargame.World.Theater;

/// <summary>
/// Munition stock held by a <see cref="TheaterSite"/> (pier, shipyard, depot, or missile pad).
/// </summary>
public sealed class VlsStock
{
    public int Sm6 { get; set; }
    public int Nsm { get; set; }
    public int Tomahawk { get; set; }
    public int Torpedo { get; set; }

    public int Total => Sm6 + Nsm + Tomahawk + Torpedo;

    public void Clear()
    {
        Sm6 = 0;
        Nsm = 0;
        Tomahawk = 0;
        Torpedo = 0;
    }

    public void ScaleBy(float keepRatio)
    {
        float r = Mathf.Clamp(keepRatio, 0f, 1f);
        Sm6 = Mathf.Clamp(Mathf.RoundToInt(Sm6 * r), 0, Sm6);
        Nsm = Mathf.Clamp(Mathf.RoundToInt(Nsm * r), 0, Nsm);
        Tomahawk = Mathf.Clamp(Mathf.RoundToInt(Tomahawk * r), 0, Tomahawk);
        Torpedo = Mathf.Clamp(Mathf.RoundToInt(Torpedo * r), 0, Torpedo);
    }
}

/// <summary>
/// Live operational wrapper around a procedural <see cref="TerrainGenerator.Site"/> with health,
/// operational readiness (<see cref="Operational01"/>), fuel &amp; VLS stocks, and shipyard repair slots.
/// </summary>
public sealed class TheaterSite
{
    public string Name { get; set; } = "";
    public TerrainGenerator.SiteKind Kind { get; set; }
    public int Landmass { get; set; }
    /// <summary>Owning side (0 = Blue/A, 1 = Red/B, -1 = neutral/unclaimed).</summary>
    public int Side { get; set; } = -1;
    /// <summary>Procedural site center (world XZ, m).</summary>
    public Vector2 Pos { get; set; }
    /// <summary>Navigable water-side berth (world XZ, m) for coastal docks; equals <see cref="Pos"/> in flat-ocean tests.</summary>
    public Vector2 DockPos { get; set; }
    public float HeightY { get; set; }

    public Vector3 WorldPos => new(Pos.X, HeightY, Pos.Y);
    public Vector3 DockWorldPos => new(DockPos.X, 0f, DockPos.Y);

    public float Hp { get; set; }
    public float MaxHp { get; set; }
    public float Operational01 => MaxHp > 0f ? Mathf.Clamp(Hp / MaxHp, 0f, 1f) : 0f;

    public float FuelTons { get; set; }
    public float MaxFuelTons { get; set; }
    /// <summary>Alias matching Section 1 contract.</summary>
    public float FuelStockTons { get => FuelTons; set => FuelTons = value; }

    public VlsStock VlsStocks { get; } = new();
    /// <summary>Alias matching Section 1 contract.</summary>
    public VlsStock MissileStock => VlsStocks;

    public int RepairCapacity { get; set; }
    /// <summary>Alias matching Section 1 contract.</summary>
    public int RepairSlots { get => RepairCapacity; set => RepairCapacity = value; }

    public bool IsDestroyed => Hp <= 0f;
    public bool IsOperational => Hp > 0f && Operational01 >= LogisticsRules.Load().SiteMinOperational;

    public event Action<TheaterSite, float> Damaged;

    public void SetOperational(float operational01)
    {
        float f = Mathf.Clamp(operational01, 0f, 1f);
        Hp = MaxHp * f;
        if (Hp <= 0f)
        {
            FuelTons = 0f;
            VlsStocks.Clear();
        }
    }

    public bool IsFriendlyTo(int shipSide) => Side >= 0 && Side == shipSide;

    public float DistanceToSite(Vector3 worldPos) =>
        new Vector2(worldPos.X - Pos.X, worldPos.Z - Pos.Y).Length();

    public float DistanceToDock(Vector3 worldPos)
    {
        var xz = new Vector2(worldPos.X, worldPos.Z);
        return Mathf.Min(xz.DistanceTo(DockPos), xz.DistanceTo(Pos));
    }

    /// <summary>
    /// Applies blast damage if <paramref name="at"/> is within <see cref="LogisticsRules.SiteRadiusM"/>,
    /// reducing <see cref="Operational01"/> and destroying proportional fuel &amp; munition stocks.
    /// </summary>
    public float ApplyBlast(Vector3 at, float explosionUnits, LogisticsRules rules = null)
    {
        if (explosionUnits <= 0f || Hp <= 0f) return 0f;
        rules ??= LogisticsRules.Load();
        float radius = Mathf.Max(rules.SiteRadiusM, 1f);
        float dXz = DistanceToSite(at);
        if (dXz > radius) return 0f;
        // High-altitude SAM intercepts above a base should not destroy ground facilities.
        if (at.Y - HeightY > radius) return 0f;

        float falloff = Mathf.Clamp(1f - dXz / radius, 0f, 1f);
        if (falloff <= 0f) return 0f;

        float prevHp = Hp;
        float dmg = explosionUnits * rules.SiteBlastDamageScale * falloff;
        Hp = Mathf.Max(0f, Hp - dmg);

        if (Hp <= 0f)
        {
            FuelTons = 0f;
            VlsStocks.Clear();
        }
        else
        {
            float keepRatio = Hp / Mathf.Max(prevHp, 1e-4f);
            FuelTons *= keepRatio;
            VlsStocks.ScaleBy(keepRatio);
        }

        Damaged?.Invoke(this, prevHp - Hp);
        return prevHp - Hp;
    }

    public static TheaterSite FromProceduralSite(
        TerrainGenerator.Site site,
        Func<Vector2, float> heightAt = null,
        LogisticsRules rules = null)
    {
        rules ??= LogisticsRules.Load();
        int side = DefaultSideFor(site);
        float maxHp = DefaultHpFor(site.Kind, rules);
        float heightY = 0f;
        if (heightAt != null)
            heightY = Mathf.Max(0f, heightAt(site.Pos));
        else if (!float.IsNaN(site.Height))
            heightY = Mathf.Max(0f, site.Height);

        var ts = new TheaterSite
        {
            Name = site.Name ?? site.Kind.ToString(),
            Kind = site.Kind,
            Landmass = site.Landmass,
            Side = side,
            Pos = site.Pos,
            DockPos = ResolveDockPos(site, heightAt),
            HeightY = heightY,
            MaxHp = maxHp,
            Hp = maxHp,
        };

        PopulateInitialStocks(ts, rules);
        return ts;
    }

    /// <summary>Creates a custom hand-authored <see cref="TheaterSite"/> with full HP, stocks, and dock berth resolution.</summary>
    public static TheaterSite CreateCustomSite(
        string name,
        TerrainGenerator.SiteKind kind,
        int side,
        Vector2 pos,
        int landmass = -1,
        Func<Vector2, float> heightAt = null,
        LogisticsRules rules = null)
    {
        rules ??= LogisticsRules.Load();
        float maxHp = DefaultHpFor(kind, rules);
        float heightY = 0f;
        if (heightAt != null)
            heightY = Mathf.Max(0f, heightAt(pos));

        var probeSite = new TerrainGenerator.Site
        {
            Name = name ?? kind.ToString(),
            Kind = kind,
            Pos = pos,
            Landmass = landmass,
        };

        var ts = new TheaterSite
        {
            Name = probeSite.Name,
            Kind = kind,
            Landmass = landmass,
            Side = side,
            Pos = pos,
            DockPos = ResolveDockPos(probeSite, heightAt),
            HeightY = heightY,
            MaxHp = maxHp,
            Hp = maxHp,
        };

        PopulateInitialStocks(ts, rules);
        return ts;
    }

    private static int DefaultSideFor(TerrainGenerator.Site site)
    {
        if (!string.IsNullOrEmpty(site.Name))
        {
            if (site.Name.StartsWith("A ", StringComparison.Ordinal)) return 0;
            if (site.Name.StartsWith("B ", StringComparison.Ordinal)) return 1;
        }
        if (site.Landmass == 0) return 0;
        if (site.Landmass == 1) return 1;
        return -1;
    }

    private static float DefaultHpFor(TerrainGenerator.SiteKind kind, LogisticsRules rules) => kind switch
    {
        TerrainGenerator.SiteKind.Base => rules.DefaultBaseHp,
        TerrainGenerator.SiteKind.Harbour => rules.DefaultHarbourHp,
        TerrainGenerator.SiteKind.Depot => rules.DefaultDepotHp,
        TerrainGenerator.SiteKind.Shipyard => rules.DefaultShipyardHp,
        TerrainGenerator.SiteKind.Pier => rules.DefaultPierHp,
        TerrainGenerator.SiteKind.Radar => rules.DefaultRadarHp,
        TerrainGenerator.SiteKind.Missile => rules.DefaultMissileSiteHp,
        _ => rules.DefaultBaseHp,
    };

    private static void PopulateInitialStocks(TheaterSite ts, LogisticsRules rules)
    {
        if (ts.Side < 0) return;

        switch (ts.Kind)
        {
            case TerrainGenerator.SiteKind.Depot:
                ts.MaxFuelTons = rules.DefaultDepotFuelTons;
                ts.FuelTons = rules.DefaultDepotFuelTons;
                ts.VlsStocks.Sm6 = rules.DefaultDepotSm6;
                ts.VlsStocks.Nsm = rules.DefaultDepotNsm;
                ts.VlsStocks.Tomahawk = rules.DefaultDepotTomahawk;
                ts.VlsStocks.Torpedo = rules.DefaultDepotTorpedo;
                break;
            case TerrainGenerator.SiteKind.Shipyard:
                ts.MaxFuelTons = rules.DefaultPierFuelTons;
                ts.FuelTons = rules.DefaultPierFuelTons;
                ts.VlsStocks.Sm6 = rules.DefaultPierSm6;
                ts.VlsStocks.Nsm = rules.DefaultPierNsm;
                ts.VlsStocks.Tomahawk = rules.DefaultPierTomahawk;
                ts.VlsStocks.Torpedo = rules.DefaultPierTorpedo;
                ts.RepairCapacity = rules.DefaultShipyardRepairSlots;
                break;
            case TerrainGenerator.SiteKind.Pier:
                ts.MaxFuelTons = rules.DefaultPierFuelTons;
                ts.FuelTons = rules.DefaultPierFuelTons;
                ts.VlsStocks.Sm6 = rules.DefaultPierSm6;
                ts.VlsStocks.Nsm = rules.DefaultPierNsm;
                ts.VlsStocks.Tomahawk = rules.DefaultPierTomahawk;
                ts.VlsStocks.Torpedo = rules.DefaultPierTorpedo;
                break;
            case TerrainGenerator.SiteKind.Harbour:
                ts.MaxFuelTons = rules.DefaultPierFuelTons;
                ts.FuelTons = rules.DefaultPierFuelTons;
                ts.VlsStocks.Sm6 = rules.DefaultPierSm6 / 2;
                ts.VlsStocks.Nsm = rules.DefaultPierNsm / 2;
                ts.VlsStocks.Tomahawk = rules.DefaultPierTomahawk / 2;
                ts.VlsStocks.Torpedo = rules.DefaultPierTorpedo / 2;
                break;
            case TerrainGenerator.SiteKind.Base:
                ts.MaxFuelTons = rules.DefaultPierFuelTons * 0.5f;
                ts.FuelTons = ts.MaxFuelTons;
                ts.VlsStocks.Sm6 = rules.DefaultPierSm6 / 2;
                ts.VlsStocks.Nsm = rules.DefaultPierNsm;
                break;
            case TerrainGenerator.SiteKind.Missile:
                ts.VlsStocks.Nsm = 8;
                break;
        }
    }

    private static Vector2 ResolveDockPos(TerrainGenerator.Site site, Func<Vector2, float> heightAt)
    {
        if (heightAt == null) return site.Pos;
        if (site.Kind is not (TerrainGenerator.SiteKind.Pier or TerrainGenerator.SiteKind.Shipyard or TerrainGenerator.SiteKind.Harbour))
            return site.Pos;
        if (heightAt(site.Pos) <= -3.5f) return site.Pos;

        // Coastal pads sit inland from their carved water basin; find the nearest deep-water berth with open egress.
        for (float r = 80f; r <= 1350f; r += 40f)
        {
            Vector2 best = default;
            float bestDepth = float.MaxValue;
            for (int k = 0; k < 32; k++)
            {
                Vector2 dir = Vector2.FromAngle(k * MathF.Tau / 32f);
                Vector2 p = site.Pos + dir * r;
                float h = heightAt(p);
                if (h > -4.0f) continue;
                // Ensure the berth connects outward to navigable sea rather than an isolated depression.
                if (heightAt(p + dir * 160f) > -3.5f || heightAt(p + dir * 360f) > -3.5f) continue;
                if (h < bestDepth)
                {
                    bestDepth = h;
                    best = p;
                }
            }
            if (bestDepth < float.MaxValue) return best;
        }
        return site.Pos;
    }
}
