using System.Diagnostics;

namespace NavalWargame.Ships.Planing;

/// <summary>Dev-only CPU time buckets for the jet ski FPS run (ms summed since the last Reset).</summary>
public static class PlaningPerf
{
    public static double Craft, Spray, Wake, Rider;
    public static long Now => Stopwatch.GetTimestamp();
    public static double Ms(long t0) => (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
    public static void Reset() => Craft = Spray = Wake = Rider = 0;
}
