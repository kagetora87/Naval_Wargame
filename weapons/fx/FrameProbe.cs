using System;
using System.Collections.Generic;

namespace NavalWargame.Weapons.Fx;

/// <summary>Test-only hitch finder (the repeat-blast 148 ms frame, b26). Work that runs spread over frames notes its
/// main-thread ms here; a test's spike line then reads what ran in that frame, plus the .NET garbage collections
/// and their pause time since the last frame. Costs nothing unless a test calls <see cref="Take"/>.</summary>
public static class FrameProbe
{
    public static bool On;
    private static readonly List<string> _notes = new();
    private static int _g0 = GC.CollectionCount(0), _g1 = GC.CollectionCount(1), _g2 = GC.CollectionCount(2);
    private static TimeSpan _pause = GC.GetTotalPauseDuration();
    private static long _alloc = GC.GetTotalAllocatedBytes();

    public static void Note(string what, double ms) { if (On && ms >= 0.5) _notes.Add($"{what} {ms:0.0}"); }

    private static readonly Dictionary<string, int> _made = new();
    /// <summary>Something new began this frame (an emitter by name, a foam patch): counted per name.</summary>
    public static void Made(string what) { if (On) _made[what] = _made.TryGetValue(what, out int n) ? n + 1 : 1; }

    /// <summary>What happened since the last call (call once per frame).</summary>
    public static string Take()
    {
        int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
        var pause = GC.GetTotalPauseDuration();
        long alloc = GC.GetTotalAllocatedBytes();
        string s = $"gc {g0 - _g0}/{g1 - _g1}/{g2 - _g2} pause {(pause - _pause).TotalMilliseconds:0.0} ms, alloc {(alloc - _alloc) / 1048576.0:0.0} MB" +
                   (_notes.Count > 0 ? ", ran: " + string.Join(", ", _notes) : "") +
                   (_made.Count > 0 ? ", new: " + string.Join(" ", System.Linq.Enumerable.Select(_made, kv => kv.Value > 1 ? $"{kv.Key}x{kv.Value}" : kv.Key)) : "");
        _g0 = g0; _g1 = g1; _g2 = g2; _pause = pause; _alloc = alloc; _notes.Clear(); _made.Clear();
        return s;
    }
}
