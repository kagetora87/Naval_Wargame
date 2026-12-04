using System.Collections.Generic;
using Godot;

namespace NavalWargame.Weapons.Gun;

/// <summary>
/// The air distortion a fast round leaves behind it: the points the round passed, each shimmering for
/// <see cref="Life"/> seconds and widening as it fades. <see cref="ShimmerPost"/> draws it as a strip over the
/// finished picture, never narrower than <see cref="MinPixels"/> on screen so it still reads from RTS height, and
/// faded out past <see cref="FadeDistance"/>. The owner feeds points with <see cref="Add"/> and calls
/// <see cref="Stop"/> when the round is gone; the trail is dropped once its last point has faded.
/// </summary>
public sealed class ShimmerTrail
{
    public float Life = 0.25f, WidthHead = 0.4f, WidthTail = 1.2f, MinPixels = 1.5f, FadeDistance = 2500f;

    public struct P { public Vector3 Pos; public float T; }
    public readonly List<P> Points = new();
    public float T;
    public bool Stopped;

    public void Add(Vector3 p) => Points.Add(new P { Pos = p, T = T });
    public void Stop() => Stopped = true;

    /// <summary>Ages the trail; false once it is finished and empty.</summary>
    public bool Step(float dt)
    {
        T += dt;
        while (Points.Count > 0 && T - Points[0].T > Life) Points.RemoveAt(0);
        return !(Stopped && Points.Count < 2);
    }
}
