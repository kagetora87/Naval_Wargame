using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Sm6;
using NavalWargame.World.Theater;

namespace NavalWargame.World.Campaign;

/// <summary>
/// Serializable cross-sortie campaign snapshot capturing procedural seed, campaign clock,
/// operational <see cref="TheaterSite"/> inventories/health, persistent unit fuel, VLS magazines,
/// <see cref="HullState"/> section damage, and active shipyard repair queues.
/// Supports JSON round-trip and off-screen inter-sortie progression (<see cref="AdvanceBetweenSorties"/>)
/// under both <see cref="CampaignMode.CompressedOperational"/> and <see cref="CampaignMode.RealisticTraining"/>.
/// </summary>
public sealed class CampaignState
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        IncludeFields = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public int Seed = 11;
    public double CampaignClockHours;
    public CampaignMode Mode = CampaignMode.CompressedOperational;
    public List<SiteSnapshot> Sites = new();
    public List<UnitSnapshot> Units = new();

    public sealed class SiteSnapshot
    {
        public string Name = "";
        public string Kind = "";
        public int Side = -1;
        public float Hp;
        public float MaxHp;
        public float Operational01;
        public float FuelTons;
        public float MaxFuelTons;
        public int Sm6;
        public int Nsm;
        public int Tomahawk;
        public int Torpedo;
        public int RepairSlots;
    }

    public sealed class SectionSnapshot
    {
        public int Index;
        public float Hp;
        public float MaxHp;
        public bool Destroyed;
        public float Water;
        public float Fire;
    }

    public sealed class UnitSnapshot
    {
        public string Name = "";
        public int Side;
        public string UnitType = "";
        public float PosX;
        public float PosZ;
        public float HeadingDeg;
        public bool Sunk;
        public float FuelTons;
        public float MaxFuelTons;
        public int Sm6Expended;
        public int Sm6Max;
        public int NsmExpended;
        public int NsmMax;
        public int TorpedoesRemaining;
        public int TorpedoesMax;
        public string DockedSiteName = "";
        public float ShipyardRepairHoursRemaining;
        public List<SectionSnapshot> HullSections = new();
        public List<string> DownSystems = new();
        public List<string> PermanentDownSystems = new();
    }

    /// <summary>Captures live theater sites and all active naval units from the scene tree.</summary>
    public static CampaignState Capture(SceneTree tree = null, double campaignClockHours = 0.0)
    {
        var rules = CampaignRules.Load();
        var state = new CampaignState
        {
            Seed = TerrainWorld.Current?.Gen?.Seed ?? 11,
            CampaignClockHours = campaignClockHours,
            Mode = rules.Mode,
        };

        var reg = TheaterSiteRegistry.Current;
        if (reg != null)
        {
            foreach (var s in reg.Sites)
            {
                state.Sites.Add(new SiteSnapshot
                {
                    Name = s.Name,
                    Kind = s.Kind.ToString(),
                    Side = s.Side,
                    Hp = s.Hp,
                    MaxHp = s.MaxHp,
                    Operational01 = s.Operational01,
                    FuelTons = s.FuelTons,
                    MaxFuelTons = s.MaxFuelTons,
                    Sm6 = s.VlsStocks.Sm6,
                    Nsm = s.VlsStocks.Nsm,
                    Tomahawk = s.VlsStocks.Tomahawk,
                    Torpedo = s.VlsStocks.Torpedo,
                    RepairSlots = s.RepairSlots,
                });
            }
        }

        foreach (var ship in Ship.All)
        {
            if (ship == null || !GodotObject.IsInstanceValid(ship)) continue;
            var u = new UnitSnapshot
            {
                Name = ship.Name,
                Side = ship.Side,
                UnitType = ship.GetType().Name,
                PosX = ship.GlobalPosition.X,
                PosZ = ship.GlobalPosition.Z,
                HeadingDeg = ship.CurrentHeadingDeg,
                Sunk = ship.Sunk,
                FuelTons = ship.Fuel?.FuelTons ?? 0f,
                MaxFuelTons = ship.Fuel?.MaxFuelTons ?? 0f,
                DockedSiteName = ship.Unrep?.DockedSite?.Name ?? "",
            };

            // Capture VLS / missile magazines
            for (int i = 0; i < ship.GetChildCount(); i++)
            {
                var ch = ship.GetChild(i);
                if (ch is Sm6VlsLauncher sm6)
                {
                    u.Sm6Expended += sm6.ExpendedCount;
                    u.Sm6Max += sm6.MaxCells;
                }
                else if (ch is NsmLauncher nsm)
                {
                    u.NsmExpended += nsm.ExpendedCount;
                    u.NsmMax += nsm.Cells.Count;
                }
            }

            if (ship is Submarine sub && sub.Torpedoes != null)
            {
                u.TorpedoesRemaining = sub.Torpedoes.TotalRounds;
                u.TorpedoesMax = sub.SubSettings?.TorpedoCapacity ?? sub.Torpedoes.TotalRounds;
            }

            // Capture HullState section HP, destroyed flags, and knocked-out systems
            var hs = ship.Damage?.State;
            if (hs != null)
            {
                float missingHp = 0f;
                foreach (var sec in hs.Sections)
                {
                    u.HullSections.Add(new SectionSnapshot
                    {
                        Index = sec.Index,
                        Hp = sec.Hp,
                        MaxHp = sec.MaxHp,
                        Destroyed = sec.Destroyed,
                        Water = sec.Water,
                        Fire = sec.Fire,
                    });
                    missingHp += Mathf.Max(0f, sec.MaxHp - sec.Hp);
                }
                foreach (var kv in hs.Systems)
                {
                    if (kv.Value.Down) u.DownSystems.Add(kv.Key);
                    if (kv.Value.Permanent) u.PermanentDownSystems.Add(kv.Key);
                }
                if (missingHp > 0.5f && !ship.Sunk)
                {
                    float rateHpPerHr = Mathf.Max(rules.BetweenSortieShipyardHpPerHour / rules.EffectiveTimeScale, 1f);
                    u.ShipyardRepairHoursRemaining = missingHp / rateHpPerHr;
                }
            }

            state.Units.Add(u);
        }

        return state;
    }

    /// <summary>
    /// Simulates off-screen inter-sortie shipyard repairs, docked VLS reload, and intact depot fuel
    /// replenishment over <paramref name="hours"/> scaled by <paramref name="rules"/> (<see cref="CampaignMode"/>).
    /// </summary>
    public void AdvanceBetweenSorties(double hours, CampaignRules rules = null)
    {
        if (hours <= 0.0) return;
        rules ??= CampaignRules.Load();
        CampaignClockHours += hours;

        float scale = Mathf.Max(rules.EffectiveTimeScale, 0.005f);
        float effHours = (float)(hours / scale);

        // Index sites by name for docked ship lookups
        var siteByName = new Dictionary<string, SiteSnapshot>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in Sites)
            siteByName[s.Name] = s;

        // 1. Intact depots/piers replenish fuel stocks between sorties
        foreach (var s in Sites)
        {
            if (s.Operational01 < 0.35f) continue;
            if (s.Kind is "Depot" or "Pier" or "Shipyard" or "Base")
            {
                float gain = rules.BetweenSortieDepotFuelTonsPerHour * effHours * s.Operational01;
                s.FuelTons = Mathf.Min(s.MaxFuelTons, s.FuelTons + gain);
            }
        }

        // 2. Docked units receive shipyard hull repairs, VLS reloads, and fuel top-off
        foreach (var u in Units)
        {
            if (u.Sunk) continue;
            SiteSnapshot dock = !string.IsNullOrEmpty(u.DockedSiteName) && siteByName.TryGetValue(u.DockedSiteName, out var ds) ? ds : null;
            bool intactDock = dock != null && dock.Operational01 >= 0.35f;

            // Fuel top-off at intact pier/shipyard
            if (intactDock && u.MaxFuelTons > 0f && u.FuelTons < u.MaxFuelTons && dock.FuelTons > 0f)
            {
                float need = u.MaxFuelTons - u.FuelTons;
                float xfer = Mathf.Min(need, dock.FuelTons);
                u.FuelTons += xfer;
                dock.FuelTons -= xfer;
            }

            // VLS reload at intact pier/shipyard
            if (intactDock && (dock.Kind is "Pier" or "Shipyard"))
            {
                float hrsPerCell = Mathf.Max(rules.BetweenSortieVlsHoursPerCell * scale, 0.05f);
                int maxCells = Mathf.FloorToInt((float)(hours / hrsPerCell) * dock.Operational01);
                if (maxCells > 0 && u.Sm6Expended > 0 && dock.Sm6 > 0)
                {
                    int reload = Mathf.Min(maxCells, Mathf.Min(u.Sm6Expended, dock.Sm6));
                    u.Sm6Expended -= reload;
                    dock.Sm6 -= reload;
                    maxCells -= reload;
                }
                if (maxCells > 0 && u.NsmExpended > 0 && dock.Nsm > 0)
                {
                    int reload = Mathf.Min(maxCells, Mathf.Min(u.NsmExpended, dock.Nsm));
                    u.NsmExpended -= reload;
                    dock.Nsm -= reload;
                }
            }

            // Shipyard permanent & temporary hull repair
            if (intactDock && dock.Kind == "Shipyard" && u.HullSections.Count > 0)
            {
                float hpBudget = rules.BetweenSortieShipyardHpPerHour * effHours * dock.Operational01;
                foreach (var sec in u.HullSections)
                {
                    sec.Fire = 0f;
                    sec.Water = 0f;
                    if (hpBudget <= 0f) continue;
                    float missing = Mathf.Max(0f, sec.MaxHp - sec.Hp);
                    if (missing > 0f)
                    {
                        float add = Mathf.Min(missing, hpBudget);
                        sec.Hp += add;
                        hpBudget -= add;
                    }
                    if (sec.Destroyed && sec.Hp >= sec.MaxHp * 0.5f)
                        sec.Destroyed = false;
                }

                float remainingMissing = 0f;
                foreach (var sec in u.HullSections)
                    remainingMissing += Mathf.Max(0f, sec.MaxHp - sec.Hp);

                if (remainingMissing <= 0.5f)
                {
                    u.DownSystems.Clear();
                    u.PermanentDownSystems.Clear();
                    u.ShipyardRepairHoursRemaining = 0f;
                }
                else
                {
                    float rateHpPerHr = Mathf.Max(rules.BetweenSortieShipyardHpPerHour / scale, 1f);
                    u.ShipyardRepairHoursRemaining = remainingMissing / rateHpPerHr;
                }
            }
        }
    }

    /// <summary>Restores captured sites and unit states (fuel, VLS magazines, hull damage) into the live scene.</summary>
    public int Apply(SceneTree tree = null)
    {
        int restored = 0;

        var reg = TheaterSiteRegistry.Current;
        if (reg != null)
        {
            foreach (var snap in Sites)
            {
                var site = reg.Find(snap.Name);
                if (site == null) continue;
                site.Hp = Mathf.Clamp(snap.Hp, 0f, site.MaxHp);
                site.FuelTons = Mathf.Clamp(snap.FuelTons, 0f, site.MaxFuelTons);
                site.VlsStocks.Sm6 = Mathf.Max(0, snap.Sm6);
                site.VlsStocks.Nsm = Mathf.Max(0, snap.Nsm);
                site.VlsStocks.Tomahawk = Mathf.Max(0, snap.Tomahawk);
                site.VlsStocks.Torpedo = Mathf.Max(0, snap.Torpedo);
                restored++;
            }
        }

        var unitByName = new Dictionary<string, UnitSnapshot>(StringComparer.OrdinalIgnoreCase);
        foreach (var u in Units)
            unitByName[u.Name] = u;

        foreach (var ship in Ship.All)
        {
            if (ship == null || !GodotObject.IsInstanceValid(ship)) continue;
            if (!unitByName.TryGetValue(ship.Name, out var u)) continue;

            if (u.Sunk)
            {
                ship.Sunk = true;
                ship.Visible = false;
                restored++;
                continue;
            }

            if (ship.Fuel != null && u.MaxFuelTons > 0f)
                ship.Fuel.FuelTons = Mathf.Clamp(u.FuelTons, 0f, ship.Fuel.MaxFuelTons);

            // Restore VLS / missile expended counts
            int sm6Rem = u.Sm6Expended;
            int nsmRem = u.NsmExpended;
            for (int i = 0; i < ship.GetChildCount(); i++)
            {
                var ch = ship.GetChild(i);
                if (ch is Sm6VlsLauncher sm6)
                {
                    int targetExp = Mathf.Clamp(sm6Rem, 0, sm6.MaxCells);
                    sm6Rem -= targetExp;
                    while (sm6.ExpendedCount > targetExp && sm6.ReloadOneCell()) { }
                    if (sm6.ExpendedCount < targetExp)
                        sm6.ExpendCells(targetExp - sm6.ExpendedCount);
                }
                else if (ch is NsmLauncher nsm)
                {
                    int targetExp = Mathf.Clamp(nsmRem, 0, nsm.Cells.Count);
                    nsmRem -= targetExp;
                    for (int c = 0; c < nsm.Cells.Count; c++)
                    {
                        bool fired = c < targetExp;
                        nsm.Cells[c].Fired = fired;
                        if (nsm.Cells[c].Round != null && GodotObject.IsInstanceValid(nsm.Cells[c].Round))
                            nsm.Cells[c].Round.Visible = !fired;
                    }
                }
            }

            if (ship is Submarine sub && sub.Torpedoes != null && u.TorpedoesMax > 0)
                sub.Torpedoes.TotalRounds = Mathf.Clamp(u.TorpedoesRemaining, 0, u.TorpedoesMax);

            // Restore HullState sections and system status
            var hs = ship.Damage?.State;
            if (hs != null && u.HullSections.Count > 0)
            {
                foreach (var secSnap in u.HullSections)
                {
                    if (secSnap.Index < 0 || secSnap.Index >= hs.Sections.Count) continue;
                    var sec = hs.Sections[secSnap.Index];
                    sec.Hp = Mathf.Clamp(secSnap.Hp, 0f, sec.MaxHp);
                    sec.Destroyed = secSnap.Destroyed;
                    sec.Water = Mathf.Max(0f, secSnap.Water);
                    sec.Fire = Mathf.Clamp(secSnap.Fire, 0f, 1f);
                }
                var downSet = new HashSet<string>(u.DownSystems, StringComparer.Ordinal);
                var permSet = new HashSet<string>(u.PermanentDownSystems, StringComparer.Ordinal);
                foreach (var kv in hs.Systems)
                {
                    kv.Value.Down = downSet.Contains(kv.Key);
                    kv.Value.Permanent = permSet.Contains(kv.Key);
                }
                ship.DamageSettle = hs.Settle(ship.Draft);
                ship.DamageTrimDeg = hs.TrimDeg;
                ship.SpeedFactor = hs.SpeedFactor;
            }
            restored++;
        }

        return restored;
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOpts);

    public static CampaignState FromJson(string json) =>
        string.IsNullOrWhiteSpace(json) ? new CampaignState() : JsonSerializer.Deserialize<CampaignState>(json, JsonOpts) ?? new CampaignState();

    public Error SaveToFile(string path)
    {
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        if (f == null) return FileAccess.GetOpenError();
        f.StoreString(ToJson());
        return Error.Ok;
    }

    public static CampaignState LoadFromFile(string path)
    {
        if (!FileAccess.FileExists(path)) return null;
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (f == null) return null;
        return FromJson(f.GetAsText());
    }
}
