using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Weapons.Parts;

/// <summary>
/// A gun's ready ammunition in game terms: rounds at hand, time to refill once empty, and rounds kept below to
/// refill from. Guns point at a magazine file by path. Files live in `res://weapons/parts/magazines/`.
/// </summary>
[GlobalClass]
public partial class MagazineSettings : Resource, IReadout
{
    public const string Folder = "res://weapons/parts/magazines";

    /// <summary>Name shown to the player and on the Tuning screen.</summary>
    [Export] public string DisplayName = "Magazine";
    /// <summary>Rounds ready to fire (drum, box, belt). Placeholder.</summary>
    [Export(PropertyHint.Range, "1,5000,1")] public int Capacity = 100;
    /// <summary>Time to refill the ready rounds once they run out (s). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,600,0.5")] public float ReloadTime = 30f;
    /// <summary>Rounds kept below to refill from (0 = unlimited). When they run out the gun is out of ammunition
    /// until resupplied. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,100000,1")] public int Reserve = 0;

    public string Readout() =>
        $"{Capacity} rounds ready, refilled in {ReloadTime:0.#} s"
        + (Reserve > 0 ? $"; {Capacity + Reserve} rounds carried in all ({Reserve / Mathf.Max(Capacity, 1)} refills)" : "; unlimited reserve");
}

/// <summary>Ammunition state of one gun: ready rounds, reserve, and the refill in progress.</summary>
public sealed class Magazine
{
    public readonly MagazineSettings S;
    public int Rounds { get; private set; }
    public int Reserve { get; private set; }
    public float ReloadLeft { get; private set; }
    public bool Reloading => ReloadLeft > 0f;
    public bool Empty => Rounds <= 0;
    /// <summary>No ready rounds and nothing left to refill from.</summary>
    public bool OutOfAmmo => Rounds <= 0 && !Reloading && S.Reserve > 0 && Reserve <= 0;

    public Magazine(MagazineSettings s)
    {
        S = s ?? new MagazineSettings();
        Rounds = S.Capacity;
        Reserve = S.Reserve;
    }

    /// <summary>Takes one round. Returns true when that emptied the ready rounds and a refill started.</summary>
    public bool Take()
    {
        if (Rounds <= 0) return false;
        Rounds--;
        if (Rounds > 0) return false;
        if (S.Reserve > 0 && Reserve <= 0) return false;
        ReloadLeft = Mathf.Max(S.ReloadTime, 1e-4f);
        return true;
    }

    /// <summary>Runs the refill (only while canReload, e.g. a gunner is at the gun). Returns true when it finished.</summary>
    public bool Tick(float dt, bool canReload = true)
    {
        if (ReloadLeft <= 0f || !canReload) return false;
        ReloadLeft -= dt;
        if (ReloadLeft > 0f) return false;
        ReloadLeft = 0f;
        int n = S.Reserve > 0 ? Mathf.Min(S.Capacity, Reserve) : S.Capacity;
        if (S.Reserve > 0) Reserve -= n;
        Rounds = n;
        return true;
    }

    /// <summary>Rounds missing across reserve and ready magazine.</summary>
    public int MissingRounds => S.Reserve > 0
        ? Mathf.Max(0, S.Reserve - Reserve) + Mathf.Max(0, S.Capacity - Rounds)
        : Mathf.Max(0, S.Capacity - Rounds);

    /// <summary>Adds up to <paramref name="count"/> rounds (into reserve first if finite, else ready rounds). Returns added count.</summary>
    public int RefillRounds(int count)
    {
        if (count <= 0) return 0;
        int added = 0;
        if (S.Reserve > 0)
        {
            int addRes = Mathf.Min(count, Mathf.Max(0, S.Reserve - Reserve));
            Reserve += addRes;
            added += addRes;
            count -= addRes;
        }
        if (count > 0)
        {
            int addRdy = Mathf.Min(count, Mathf.Max(0, S.Capacity - Rounds));
            Rounds += addRdy;
            added += addRdy;
            if (Rounds >= S.Capacity) ReloadLeft = 0f;
        }
        return added;
    }

    /// <summary>Resupply: reserve back to full.</summary>
    public void Resupply() => Reserve = S.Reserve;
}
