using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Ships.Hulls;

/// <summary>
/// The live damage state of one ship under the damage rules: section hit points, knocked-out systems, fires, flood
/// water, damage control and sinking. Plain C# with no scene nodes, so the Tuning screen readouts and the headless
/// self-test run exactly the code the game runs. <see cref="ShipDamage"/> wraps it for a ship in the scene.
/// </summary>
public sealed class HullState
{
    public sealed class Section
    {
        public HullSectionSettings S;
        public int Index;
        public float Hp;
        public bool Destroyed;
        public float Water;            // t
        public float Breach;           // flood rate, t/s
        public float Fire;             // intensity 0-1 (0 = no fire)
        public float FireAge;          // s
        public float DcResponseTimer;  // s remaining before RRT/hose team gets water on this fire
        public float MagazineHeat01;   // 0-1 heat buildup toward secondary cook-off
        public bool MagazineCookedOff;
        public float ListBias;         // -1 port .. +1 starboard asymmetric flooding bias
        public float MaxHp => S.HitPoints;
    }

    public sealed class SystemState
    {
        public string Name;
        public int Section;
        public bool Down;
        public bool Permanent;         // its section is destroyed
        public float Repair;           // 0-1 progress
    }

    public readonly HullClassSettings Hull;
    public readonly DamageRules Rules;
    public readonly List<Section> Sections = new();
    public readonly Dictionary<string, SystemState> Systems = new();
    public bool Foundering { get; private set; }
    public bool Sunk { get; private set; }
    public float SinkProgress { get; private set; }      // 0-1 once foundering
    public float Time { get; private set; }

    /// <summary>Standing commander Damage Control policy (used when FightHurtRules.Enabled == true).</summary>
    public DcPolicy DcPolicy = DcPolicy.Standard;
    /// <summary>Standing automatic Power &amp; Chilled Water load-shedding policy (used when FightHurtRules.Enabled == true).</summary>
    public LoadShedPolicy LoadShedPolicy = LoadShedPolicy.CombatFirst;
    /// <summary>Optional Repair Locker count override (0 = resolve from hull class / FightHurtRules defaults).</summary>
    public int RepairLockerCountOverride;
    /// <summary>PESTO Damage Control efficiency multiplier (1.0 when PESTO is disabled).</summary>
    public float DcEfficiencyMultiplier = 1f;
    /// <summary>Shared ship services state (Power, Chilled Water, list penalties, cook-off risk).</summary>
    public ShipServices Services { get; } = new();
    /// <summary>Active Repair Locker assignments from the most recent Fight-Hurt DC tick.</summary>
    public readonly List<DcAssignment> ActiveDcAssignments = new();

    public event Action<string, bool> SystemChanged;     // name, up
    public event Action<Section> SectionDestroyed;
    public event Action<Section> FireStarted;
    public event Action<Section> FireOut;
    public event Action<Section> MagazineCookOff;
    public event Action Foundered;
    public event Action WentUnder;
    /// <summary>Every hit: section, damage dealt (HP).</summary>
    public event Action<Section, float> Damaged;

    private readonly RandomNumberGenerator _rng = new();

    public HullState(HullClassSettings hull, DamageRules rules, ulong seed = 0)
    {
        Hull = hull; Rules = rules;
        if (seed != 0) _rng.Seed = seed; else _rng.Randomize();
        int i = 0;
        foreach (var s in hull.SectionList)
        {
            Sections.Add(new Section { S = s, Index = i, Hp = s.HitPoints });
            foreach (string name in s.Systems)
                Systems.TryAdd(name, new SystemState { Name = name, Section = i });
            i++;
        }
    }

    public float Water => Sections.Sum(s => s.Water);
    public float Capacity => Sections.Sum(s => s.S.FloodCapacity);
    public float FloodShare => Mathf.Clamp(Water / Mathf.Max(Hull.ReserveBuoyancy, 1f), 0f, 1f);
    public bool IsUp(string system) => !Systems.TryGetValue(system, out var s) || !s.Down;
    /// <summary>Nothing is getting worse: no fire, no breach, no water left to pump.</summary>
    public bool Quiet => Sections.All(s => s.Fire <= 0f && s.Breach <= 0f) && Water <= 0.01f;

    /// <summary>True when this hull has temporary or permanent section/system damage eligible for Shipyard repair.</summary>
    public bool NeedsShipyardRepair =>
        !Sunk && !Foundering && (
            Sections.Any(s => s.Destroyed || s.Hp < s.MaxHp - 0.5f || s.Fire > 0f || s.Breach > 0f || s.Water > 0.1f || s.MagazineCookedOff)
            || Systems.Values.Any(sys => sys.Down || sys.Permanent));

    /// <summary>
    /// Repairs permanent and temporary section HP, destroyed sections, permanent/temporary system knockouts,
    /// fires, breaches, and flooding at a friendly <see cref="World.Theater.TheaterSite"/> Shipyard.
    /// Returns total section HP restored this step.
    /// </summary>
    public float StepShipyardRepair(float dt, float hpPerSec)
    {
        if (Sunk || Foundering || dt <= 0f || hpPerSec <= 0f) return 0f;

        float pump = Mathf.Max(Hull.PumpRate * 10f, 20f) * dt;
        foreach (var s in Sections)
        {
            if (s.Fire > 0f) { s.Fire = 0f; s.FireAge = 0f; FireOut?.Invoke(s); }
            s.Breach = 0f;
            if (s.Water > 0f) s.Water = Mathf.Max(0f, s.Water - pump);
        }

        float budget = hpPerSec * dt;
        float repairedTotal = 0f;

        // Prioritize destroyed sections first, then remaining damaged sections
        foreach (var s in Sections.OrderByDescending(x => x.Destroyed ? 1 : 0).ThenBy(x => x.Hp / Mathf.Max(x.MaxHp, 1f)))
        {
            if (budget <= 0f) break;
            float need = Mathf.Max(0f, s.MaxHp - s.Hp);
            if (need <= 0f) continue;
            float add = Mathf.Min(budget, need);
            s.Hp += add;
            budget -= add;
            repairedTotal += add;
            if (s.Destroyed && s.Hp >= s.MaxHp * 0.25f)
            {
                s.Destroyed = false;
                s.MagazineCookedOff = false;
                s.MagazineHeat01 = 0f;
            }
        }

        float sysTime = Mathf.Max(Hull.SystemRepairTime * 0.2f, 4f);
        foreach (var sys in Systems.Values)
        {
            if (!sys.Down && !sys.Permanent) continue;
            var sec = Sections[sys.Section];
            if (sec.Destroyed) continue;
            sys.Permanent = false;
            sys.Repair += dt / sysTime;
            if (sys.Repair >= 1f && sec.Hp >= sec.MaxHp * 0.5f)
            {
                sys.Down = false;
                sys.Repair = 0f;
                SystemChanged?.Invoke(sys.Name, true);
            }
        }

        var fh = FightHurtRules.Load();
        if (fh.Enabled)
            Services.Evaluate(this, fh, LoadShedPolicy);
        else
            Services.ResetHealthy();

        return repairedTotal;
    }

    /// <summary>Section at a share of the hull length (0 = stem, 1 = stern), or the nearest one.</summary>
    public int SectionAt(float along)
    {
        int best = 0; float bestD = float.MaxValue;
        foreach (var s in Sections)
        {
            if (along >= s.S.From && along <= s.S.To) return s.Index;
            float d = Mathf.Min(Mathf.Abs(along - s.S.From), Mathf.Abs(along - s.S.To));
            if (d < bestD) { bestD = d; best = s.Index; }
        }
        return best;
    }

    // ---- hits ---------------------------------------------------------------------------------------------------

    /// <summary>A warhead bursting inside one section (direct hit), with no other section in reach.</summary>
    public void DirectHit(int section, WarheadSettings w, bool belowBreachHeight) =>
        Explosion(w, i => i == section ? 0f : float.PositiveInfinity, section, belowBreachHeight);

    /// <summary>
    /// A burst near or inside the hull. <paramref name="distanceTo"/> gives the distance (m) from the burst to each
    /// section; <paramref name="inside"/> is the section it bursts inside (-1 for a burst outside the hull).
    /// The round's own kinetic damage goes to the inside section.
    /// </summary>
    public void Explosion(WarheadSettings w, Func<int, float> distanceTo, int inside, bool belowBreachHeight)
    {
        if (Foundering) return;
        foreach (var s in Sections)
        {
            float d = distanceTo(s.Index);
            if (float.IsInfinity(d)) continue;
            float dmg = Rules.ExplosionDamage(w, d, s.S.Armour, s.Index == inside);
            if (s.Index == inside) dmg += Rules.KineticDamage(w, s.S.Armour);
            if (dmg > 0f) Hit(s, dmg, belowBreachHeight, rollKnockouts: true);
            if (s.Fire <= 0f && !s.Destroyed && _rng.Randf() < Rules.FireChance(w, d)) StartFire(s);
        }
    }

    /// <summary>A round with no explosive striking one section.</summary>
    public void Kinetic(int section, WarheadSettings w, bool belowBreachHeight)
    {
        if (Foundering) return;
        var s = Sections[section];
        float dmg = Rules.KineticDamage(w, s.S.Armour);
        if (dmg > 0f) Hit(s, dmg, belowBreachHeight, rollKnockouts: true);
    }

    private void Hit(Section s, float dmg, bool breach, bool rollKnockouts)
    {
        if (breach) s.Breach += Rules.FloodRatePerHp * dmg;
        if (s.Destroyed) return;
        Damaged?.Invoke(s, dmg);
        // knock-out roll per system in the section, on the share of the section's hit points this hit took
        foreach (var sys in Systems.Values)
        {
            if (sys.Section != s.Index || sys.Down) continue;
            float chance = rollKnockouts ? Rules.KnockoutChance(dmg, s.MaxHp)
                : Mathf.Clamp(Rules.KnockoutChancePerSectionHp * dmg / Mathf.Max(s.MaxHp, 1f), 0f, 1f);  // fire: no per-hit base chance
            if (_rng.Randf() < chance) SetDown(sys, permanent: false);
        }
        s.Hp -= dmg;
        if (s.Hp <= 0f)
        {
            s.Hp = 0f;
            s.Destroyed = true;
            s.Breach += Rules.DestroyedSectionFloodRate;
            foreach (var sys in Systems.Values)
                if (sys.Section == s.Index) SetDown(sys, permanent: true);
            SectionDestroyed?.Invoke(s);
        }
    }

    private void SetDown(SystemState sys, bool permanent)
    {
        bool was = sys.Down;
        sys.Down = true; sys.Repair = 0f;
        sys.Permanent |= permanent;
        if (!was) SystemChanged?.Invoke(sys.Name, false);
    }

    public void IgniteSection(int sectionIndex, float intensity = -1f)
    {
        if (sectionIndex < 0 || sectionIndex >= Sections.Count) return;
        var s = Sections[sectionIndex];
        if (s.Destroyed) return;
        bool wasBurning = s.Fire > 0f;
        float start = intensity > 0f ? Mathf.Clamp(intensity, 0.05f, 1f) : Mathf.Max(Rules.FireStartIntensity, 0.01f);
        s.Fire = Mathf.Max(s.Fire, start);
        if (!wasBurning)
        {
            s.FireAge = 0f;
            float eff = Mathf.Clamp(DcEfficiencyMultiplier, 0.25f, 1.50f);
            s.DcResponseTimer = Rules.DcFireResponseDelaySec / eff;
            FireStarted?.Invoke(s);
        }
    }

    private void StartFire(Section s) => IgniteSection(s.Index);

    internal void NotifyFireOut(Section s) => FireOut?.Invoke(s);
    internal void NotifySystemChanged(string name, bool up) => SystemChanged?.Invoke(name, up);

    /// <summary>Triggers catastrophic secondary magazine detonation in <paramref name="magSec"/> and adjacent sections.</summary>
    internal void TriggerMagazineCookOff(Section magSec, FightHurtRules fh)
    {
        Hit(magSec, fh.CookOffSectionDamageHp, breach: true, rollKnockouts: true);
        if (magSec.Index > 0)
        {
            var prev = Sections[magSec.Index - 1];
            Hit(prev, fh.CookOffAdjacentDamageHp, breach: false, rollKnockouts: true);
            if (!prev.Destroyed) IgniteSection(prev.Index, 0.75f);
        }
        if (magSec.Index < Sections.Count - 1)
        {
            var next = Sections[magSec.Index + 1];
            Hit(next, fh.CookOffAdjacentDamageHp, breach: false, rollKnockouts: true);
            if (!next.Destroyed) IgniteSection(next.Index, 0.75f);
        }
        MagazineCookOff?.Invoke(magSec);
    }

    // ---- time ---------------------------------------------------------------------------------------------------

    public void Step(float dt)
    {
        if (Sunk || dt <= 0f) return;
        Time += dt;
        if (Foundering)
        {
            SinkProgress = Mathf.Min(SinkProgress + dt / Mathf.Max(Rules.SinkTime, 0.1f), 1f);
            if (SinkProgress >= 1f) { Sunk = true; WentUnder?.Invoke(); }
            return;
        }
        var fh = FightHurtRules.Load();
        StepFires(dt);
        float dcDt = dt * Mathf.Clamp(DcEfficiencyMultiplier, 0.25f, 1.50f);
        if (fh.Enabled)
            DcAllocator.Step(this, fh, DcPolicy, dcDt);
        else
            StepDamageControl(dcDt);
        StepFlooding(dt);
        if (fh.Enabled)
            Services.Evaluate(this, fh, LoadShedPolicy);
        else
            Services.ResetHealthy();
    }

    private void StepFires(float dt)
    {
        foreach (var s in Sections)
        {
            if (s.Fire <= 0f) continue;
            s.FireAge += dt;
            if (s.DcResponseTimer > 0f)
                s.DcResponseTimer = Mathf.Max(0f, s.DcResponseTimer - dt);
            s.Fire = Mathf.Min(s.Fire + Rules.FireGrowthRate * dt, 1f);
            float dmg = Rules.FireDamagePerSecond * s.Fire * Rules.Armour(s.S.Armour, DamageType.Fire) * dt;
            if (dmg > 0f) Hit(s, dmg, breach: false, rollKnockouts: false);
            if (s.Fire > 0.5f)
                foreach (int n in new[] { s.Index - 1, s.Index + 1 })
                    if (n >= 0 && n < Sections.Count && Sections[n].Fire <= 0f && !Sections[n].Destroyed
                        && _rng.Randf() < Rules.FireSpreadChance * s.Fire * dt)
                        StartFire(Sections[n]);
            if (s.FireAge >= Rules.FireMaxDuration) { s.Fire = 0f; s.DcResponseTimer = 0f; FireOut?.Invoke(s); }
        }
    }

    private void StepDamageControl(float dt)
    {
        int teams = Hull.DamageControlTeams;
        float rawDt = dt / Mathf.Max(Mathf.Clamp(DcEfficiencyMultiplier, 0.25f, 1.50f), 0.01f);
        var cooledMags = new HashSet<int>();

        // 1. Prioritize boundary-cooling threatened magazines (if crew has arrived on scene)
        foreach (var s in Sections.Where(x => DcAllocator.IsMagazineSection(this, x) && !x.Destroyed && !x.MagazineCookedOff
            && (IsMagazineThreatenedStandard(x) || x.MagazineHeat01 > 0.05f)).OrderByDescending(x => x.MagazineHeat01).ToList())
        {
            if (teams <= 0) break;
            if (s.Fire > 0f && s.DcResponseTimer > 0f) continue;
            teams--;
            cooledMags.Add(s.Index);
        }

        // 2. Fight worst fires first (once RRT/hose team response delay has elapsed)
        float fightScale = Mathf.Max(Rules.DcFireFightScale, 0.05f);
        foreach (var s in Sections.Where(x => x.Fire > 0f && x.DcResponseTimer <= 0f).OrderByDescending(x => x.Fire).ToList())
        {
            if (teams <= 0) break;
            teams--;
            s.Fire -= Hull.FireFightRate * fightScale * dt;
            if (s.Fire <= 0f) { s.Fire = 0f; s.DcResponseTimer = 0f; FireOut?.Invoke(s); }
        }

        // 3. Always-on magazine heat buildup & catastrophic cook-off
        var fh = FightHurtRules.Load();
        foreach (var s in Sections)
        {
            if (!DcAllocator.IsMagazineSection(this, s) || s.Destroyed || s.MagazineCookedOff) continue;
            bool threatened = IsMagazineThreatenedStandard(s);
            // If a roaring fire (>0.70) is burning directly inside the magazine, boundary cooling alone can't fully stop it
            bool overwhelmedInside = s.Fire >= 0.70f;
            if (cooledMags.Contains(s.Index) && !overwhelmedInside)
            {
                s.MagazineHeat01 = Mathf.Max(s.MagazineHeat01 - Rules.MagazineBoundaryCoolPerSec * dt, 0f);
            }
            else if (threatened)
            {
                float peakFire = s.Fire;
                if (s.Index > 0) peakFire = Mathf.Max(peakFire, Sections[s.Index - 1].Fire);
                if (s.Index < Sections.Count - 1) peakFire = Mathf.Max(peakFire, Sections[s.Index + 1].Fire);
                float intensityScale = Mathf.Clamp(peakFire / Mathf.Max(Rules.MagazineCookOffFireThreshold, 0.1f), 1f, 2.2f);
                float netRise = Rules.MagazineHeatRisePerSec * intensityScale * rawDt;
                if (cooledMags.Contains(s.Index)) netRise *= 0.45f;
                s.MagazineHeat01 = Mathf.Min(s.MagazineHeat01 + netRise, 1f);
            }
            else if (s.MagazineHeat01 > 0f)
            {
                s.MagazineHeat01 = Mathf.Max(s.MagazineHeat01 - 0.002f * rawDt, 0f);
            }
            if (s.MagazineHeat01 >= 1f && !s.MagazineCookedOff)
            {
                s.MagazineCookedOff = true;
                TriggerMagazineCookOff(s, fh);
            }
        }

        // 4. Plug breaches & repair knocked-out systems with remaining teams
        foreach (var s in Sections.Where(x => x.Breach > 0f).OrderByDescending(x => x.Breach))
        {
            if (teams <= 0) return;
            teams--;
            s.Breach = Mathf.Max(s.Breach - Hull.BreachRepairRate * dt, 0f);
        }
        if (Hull.SystemRepairTime <= 0f) return;
        foreach (var sys in Systems.Values.Where(x => x.Down && !x.Permanent))
        {
            if (teams <= 0) return;
            teams--;
            sys.Repair += dt / Hull.SystemRepairTime;
            if (sys.Repair >= 1f) { sys.Down = false; sys.Repair = 0f; SystemChanged?.Invoke(sys.Name, true); }
        }
    }

    private bool IsMagazineThreatenedStandard(Section magSec)
    {
        float thresh = Rules.MagazineCookOffFireThreshold;
        if (magSec.Fire >= thresh) return true;
        if (magSec.Index > 0 && Sections[magSec.Index - 1].Fire >= thresh) return true;
        if (magSec.Index < Sections.Count - 1 && Sections[magSec.Index + 1].Fire >= thresh) return true;
        return false;
    }

    private void StepFlooding(float dt)
    {
        foreach (var s in Sections) s.Water += s.Breach * dt;
        // pumps, shared over the flooded sections by their water
        float w = Water;
        if (w > 0f && Hull.PumpRate > 0f)
        {
            float k = Mathf.Max(1f - Hull.PumpRate * dt / w, 0f);
            foreach (var s in Sections) s.Water *= k;
        }
        // a full section spills into its neighbours
        for (int pass = 0; pass < Sections.Count; pass++)
        {
            bool moved = false;
            foreach (var s in Sections)
            {
                float extra = s.Water - s.S.FloodCapacity;
                if (extra <= 1e-4f) continue;
                var open = new[] { s.Index - 1, s.Index + 1 }.Where(n => n >= 0 && n < Sections.Count
                    && Sections[n].Water < Sections[n].S.FloodCapacity).ToList();
                if (open.Count == 0) continue;
                s.Water = s.S.FloodCapacity;
                foreach (int n in open)
                {
                    Sections[n].Water += extra / open.Count;
                    if (Mathf.Abs(s.ListBias) > 1e-3f && Mathf.Abs(Sections[n].ListBias) < 1e-3f)
                        Sections[n].ListBias = s.ListBias;
                }
                moved = true;
            }
            if (!moved) break;
        }
        bool allFull = Sections.All(s => s.Water >= s.S.FloodCapacity - 1e-3f);
        if (Water >= Hull.ReserveBuoyancy || (allFull && Sections.Any(s => s.Breach > 0f)))
        {
            Foundering = true;
            Foundered?.Invoke();
        }
    }

    // ---- what the ship shows ------------------------------------------------------------------------------------

    /// <summary>Share of ordered speed the ship can make (0-1): propulsion left, less the flooding loss.</summary>
    public float SpeedFactor
    {
        get
        {
            if (Foundering) return 0f;
            var prop = Hull.PropulsionSystems;
            float up = prop.Length == 0 ? 1f : prop.Count(IsUp) / (float)prop.Length;
            float baseSpeed = up * (1f - Rules.FloodSpeedLoss * FloodShare);
            return FightHurtRules.Load().Enabled ? baseSpeed * Services.PropulsionPowerFactor : baseSpeed;
        }
    }

    /// <summary>Trim direction from the water: +1 all at the bow, -1 all at the stern.</summary>
    private float WaterBias
    {
        get
        {
            float w = Water;
            if (w <= 0f) return 0f;
            return Mathf.Clamp(Sections.Sum(s => s.Water * (0.5f - s.S.Centre)) / w * 2f, -1f, 1f);
        }
    }

    /// <summary>How far down the ship sits (m) from flooding, and on sinking.</summary>
    public float Settle(float draft) =>
        Rules.SettleBeforeSinking * FloodShare
        + (Foundering ? (draft + Hull.HullHeight + 5f) * Mathf.SmoothStep(0f, 1f, SinkProgress) : 0f);

    /// <summary>Pitch from flooding (deg, positive = bow up, like the wave pitch).</summary>
    public float TrimDeg =>
        -WaterBias * (Rules.TrimBeforeSinking * FloodShare + (Foundering ? Rules.SinkTrim * Mathf.SmoothStep(0f, 1f, SinkProgress) : 0f));

    public string Describe()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var s in Sections)
            sb.Append($"{s.S.DisplayName}: {s.Hp:0}/{s.MaxHp:0} HP{(s.Destroyed ? " DESTROYED" : "")}, water {s.Water:0.0} t, breach {s.Breach:0.00} t/s{(s.Fire > 0f ? $", fire {s.Fire:0.00}" : "")}\n");
        var down = Systems.Values.Where(x => x.Down).Select(x => x.Name + (x.Permanent ? "(lost)" : "")).ToList();
        sb.Append($"water {Water:0.0}/{Hull.ReserveBuoyancy:0} t, speed x{SpeedFactor:0.00}, down: {(down.Count == 0 ? "none" : string.Join(", ", down))}"
            + (Foundering ? $", SINKING {SinkProgress * 100f:0}%" : ""));
        return sb.ToString();
    }
}
