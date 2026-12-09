using Godot;
using NavalWargame.Ships.Readiness;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Ships.Hulls;

/// <summary>
/// Puts a ship under the damage rules: added by <see cref="Ship"/> when its <see cref="Ship.HullClassPath"/> names a
/// hull class. Turns world-space bursts and strikes into section hits, runs the <see cref="HullState"/> each frame,
/// and shows the result on the ship: it settles and trims as it floods, slows as propulsion is lost, goes under when
/// it founders, and radars that are knocked out stop turning.
/// </summary>
public partial class ShipDamage : Node
{
    public Ship Ship;
    public HullClassSettings Hull;
    public HullState State { get; private set; }
    /// <summary>Print every hit, knock-out, fire and flooding event (on by default: the log is the test record).</summary>
    public bool Log = true;

    public override void _Ready()
    {
        State = new HullState(Hull, DamageRules.Load());
        string n = Ship.Name;
        State.SystemChanged += (sys, up) =>
        {
            if (Log) GD.Print($"damage {n}: {sys} {(up ? "back up" : "knocked out")}");
            Ship.Rig?.SetSystemUp(sys, up);
        };
        State.SectionDestroyed += s => { if (Log) GD.Print($"damage {n}: {s.S.DisplayName} destroyed"); };
        State.FireStarted += s => { if (Log) GD.Print($"damage {n}: fire in {s.S.DisplayName}"); };
        State.FireOut += s => { if (Log) GD.Print($"damage {n}: fire out in {s.S.DisplayName}"); };
        State.MagazineCookOff += s =>
        {
            if (Log) GD.Print($"damage {n}: MAGAZINE COOK-OFF in {s.S.DisplayName}!");
            // Destroy remaining VLS cells on any SM-6 launcher fitted to this ship
            foreach (Node ch in Ship.GetChildren())
                if (ch is Weapons.Sm6.Sm6VlsLauncher vls)
                    vls.DestroyAllCells();
        };
        State.Foundered += () => { if (Log) GD.Print($"damage {n}: foundering ({State.Water:0} t of water)"); };
        State.WentUnder += () => { if (Log) GD.Print($"damage {n}: sunk at t={State.Time:0} s"); };
        State.Damaged += (s, d) => { if (Log && d >= 1f) GD.Print($"damage {n}: {s.S.DisplayName} -{d:0} HP ({Mathf.Max(s.Hp - d, 0):0}/{s.MaxHp:0})"); };
        DamageSystem.Register(this);
    }

    public override void _ExitTree() => DamageSystem.Unregister(this);

    public override void _Process(double delta)
    {
        if (!DamageRules.Load().Enabled || State == null) return;
        var pesto = PestoRules.Load();
        bool pestoOn = pesto.Enabled && Ship.Readiness != null;
        State.DcEfficiencyMultiplier = pestoOn ? Ship.Readiness.DcEfficiencyFactor : 1f;
        State.Services.ChilledWaterCapFactor = pestoOn ? Ship.Readiness.CasrepChilledWaterCap : 1f;
        State.Step((float)delta);
        Ship.DamageSettle = State.Settle(Ship.Draft);
        Ship.DamageTrimDeg = State.TrimDeg;
        Ship.SpeedFactor = State.SpeedFactor;
        var fh = FightHurtRules.Load();
        if (fh.Enabled)
        {
            Ship.RadarPowerFactor = State.Services.RadarPowerFactor;
            Ship.VlsCadenceFactor = State.Services.VlsCadenceFactor;
            Ship.AecmPowerAvailable = State.Services.AecmAvailable;
            Ship.ListDeg = State.Services.ListDeg;
            Ship.FlightDeckLockedByList = State.Services.FlightDeckLockedByList;
            Ship.GunListSpreadFactor = State.Services.GunSpreadListFactor;
            Ship.CookOffRisk01 = State.Services.CookOffRisk01;
        }
        else
        {
            Ship.RadarPowerFactor = 1f;
            Ship.VlsCadenceFactor = 1f;
            Ship.AecmPowerAvailable = true;
            Ship.ListDeg = 0f;
            Ship.FlightDeckLockedByList = false;
            Ship.GunListSpreadFactor = 1f;
            Ship.CookOffRisk01 = 0f;
        }

        // Universal system-destruction effects (active regardless of Fight-Hurt toggle)
        if (!ShipSystemEffects.IsGeneratorsUp(Ship))
        {
            Ship.RadarPowerFactor = Mathf.Min(Ship.RadarPowerFactor, 0.50f);
            Ship.VlsCadenceFactor = Mathf.Min(Ship.VlsCadenceFactor, 0.50f);
            Ship.AecmPowerAvailable = false;
        }
        if (!ShipSystemEffects.IsFlightDeckUp(Ship))
            Ship.FlightDeckLockedByList = true;
        Ship.GunListSpreadFactor *= ShipSystemEffects.GunAimPenaltyFactor(Ship);
        if (pestoOn)
        {
            var r = Ship.Readiness;
            Ship.RadarPowerFactor = Mathf.Min(Ship.RadarPowerFactor, r.CasrepRadarPowerCap);
            Ship.VlsCadenceFactor = Mathf.Clamp(Ship.VlsCadenceFactor * r.AwCadenceFactor * r.CasrepVlsCadenceMult, 0.25f, 1.10f);
            Ship.SpeedFactor = Mathf.Min(Ship.SpeedFactor, r.CasrepSpeedCap);
            Ship.GunListSpreadFactor *= r.SuwGunSpreadFactor;
            if (r.CasrepFlightDeckLocked) Ship.FlightDeckLockedByList = true;
        }
        if (State.Sunk && !Ship.Sunk)
        {
            Ship.Sunk = true;
            Ship.SpawnLifeRaftsIfNeeded();
            Ship.Visible = false;
        }
    }

    // ---- geometry: the hull as a box per section ---------------------------------------------------------------

    private Vector3 Local(Vector3 world) => Ship.GlobalTransform.AffineInverse() * world;

    /// <summary>Share of the hull length at a world point (0 = stem, 1 = stern).</summary>
    public float Along(Vector3 world) => (Local(world).Z + Ship.Length * 0.5f) / Mathf.Max(Ship.Length, 0.1f);

    /// <summary>Distance (m) from a world point to a section's box (0 inside it).</summary>
    public float DistanceTo(int section, Vector3 world)
    {
        var s = State.Sections[section].S;
        Vector3 l = Local(world);
        float L = Ship.Length, hb = Ship.Beam * 0.5f;
        float settle = Ship.DamageSettle;
        Vector3 min = new(-hb, -Ship.Draft - settle, -L * 0.5f + s.From * L);
        Vector3 max = new(hb, Hull.HullHeight - settle, -L * 0.5f + s.To * L);
        Vector3 c = l.Clamp(min, max);
        return (l - c).Length();
    }

    private bool LowEnough(Vector3 world) => Local(world).Y < DamageRules.Load().BreachHeight;

    /// <summary>Rough reach check before the per-section work.</summary>
    public bool InReach(Vector3 world, float radius) =>
        (world - Ship.GlobalPosition).Length() < Ship.Length * 0.5f + Ship.Beam + Hull.HullHeight + radius;

    public void Explosion(Vector3 at, WarheadSettings w, bool direct)
    {
        if (State.Foundering) return;
        int inside = direct ? State.SectionAt(Along(at)) : -1;
        if (Log) GD.Print($"damage {Ship.Name}: {w.DisplayName} {(direct ? $"hit in {State.Sections[inside].S.DisplayName}" : "burst nearby")}");
        State.Explosion(w, i => DistanceTo(i, at), inside, LowEnough(at));
    }

    public void Kinetic(Vector3 at, WarheadSettings w)
    {
        if (State.Foundering) return;
        State.Kinetic(State.SectionAt(Along(at)), w, LowEnough(at));
    }
}
