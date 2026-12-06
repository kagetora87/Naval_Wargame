using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Sensors.Esm;

/// <summary>Tactical emitter classification assigned by ESM library matching.</summary>
public enum EmitterClass
{
    Unknown = 0,
    MilitarySearch = 1,
    FireControl = 2,
    Navigation = 3,
    Jammer = 4,
}

/// <summary>
/// One known RF emitter signature in the ESM library (`res://sensors/esm/emitters/*.tres`),
/// plus static lookup helpers matching <see cref="ActiveEmitter.EmitterId"/> to emitter class
/// and probable platform.
/// </summary>
[GlobalClass]
public partial class EmitterLibrary : Resource, IReadout
{
    public const string Root = "res://sensors/esm/emitters";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Emitter · Signature";
    /// <summary>Emitter ID string matched against ActiveEmitter.EmitterId (case-insensitive exact or substring match).</summary>
    [Export] public string EmitterId = "";
    /// <summary>Tactical classification assigned when this emitter is identified.</summary>
    [Export] public EmitterClass Class = EmitterClass.Unknown;
    /// <summary>Probable platform class reported on classified ESM bearing tracks.</summary>
    [Export] public string PlatformClass = "Unknown";

    public string Readout() =>
        $"ID \"{EmitterId}\" → {Class} · probable platform: {PlatformClass}.";

    private static List<EmitterLibrary> _entries;

    public static IReadOnlyList<EmitterLibrary> All()
    {
        if (_entries != null) return _entries;
        _entries = new List<EmitterLibrary>();
        using var dir = DirAccess.Open(Root);
        if (dir == null) return _entries;
        foreach (string f in dir.GetFiles())
        {
            if (f.EndsWith(".tres") && ResourceLoader.Load(Root.PathJoin(f)) is EmitterLibrary entry)
                _entries.Add(entry);
        }
        return _entries;
    }

    public static void Reload() => _entries = null;

    /// <summary>Matches <paramref name="emitterId"/> against the library, falling back to <paramref name="fallbackBand"/>.</summary>
    public static (EmitterClass emitterClass, string platformClass) Classify(string emitterId, EmitterBand fallbackBand)
    {
        var list = All();
        if (!string.IsNullOrEmpty(emitterId))
        {
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                if (!string.IsNullOrEmpty(e.EmitterId) && string.Equals(e.EmitterId, emitterId, StringComparison.OrdinalIgnoreCase))
                    return (e.Class, e.PlatformClass);
            }
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                if (!string.IsNullOrEmpty(e.EmitterId) && emitterId.Contains(e.EmitterId, StringComparison.OrdinalIgnoreCase))
                    return (e.Class, e.PlatformClass);
            }
        }

        return fallbackBand switch
        {
            EmitterBand.SearchRadar => (EmitterClass.MilitarySearch, "Warship / Aircraft"),
            EmitterBand.FireControlRadar => (EmitterClass.FireControl, "Combatant FC"),
            EmitterBand.ActiveSeeker => (EmitterClass.FireControl, "Active Radar Missile"),
            EmitterBand.Jammer => (EmitterClass.Jammer, "EW Platform"),
            _ => (EmitterClass.Unknown, "Unknown"),
        };
    }
}
