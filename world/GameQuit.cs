using System.Collections.Generic;
using Godot;
using NavalWargame.Water;

namespace NavalWargame.World;

/// <summary>
/// The one way to quit the game. Godot shuts .NET down (ScriptServer::finish_languages) before it
/// finalizes the RenderingDevice, and that finalize completes every still-pending async GPU readback by
/// calling its callback. The ocean's buoyancy readbacks (TextureGetDataAsync) use C# callbacks, so a quit
/// with one in flight calls into the dead runtime: an access violation at exit (0xC0000005) on a real GPU.
/// Measured on the PC 2026-12-03: quitting with a readback in flight crashed 3 of 34 runs, through GameQuit 0 of 30.
/// So: pause the tree, stop new readbacks, let the GPU frames finish until none are pending, then quit.
/// </summary>
public static class GameQuit
{
    private const int MaxWaitFrames = 30;
    private static bool _quitting;

    public static bool Quitting => _quitting;

    public static async void Request(SceneTree tree, int exitCode = 0)
    {
        if (_quitting) return;
        _quitting = true;
        tree.Paused = true;
        var oceans = new List<Ocean>();
        foreach (Node n in tree.GetNodesInGroup(Ocean.Group))
            if (n is Ocean o) { o.Fft.StopReadbacks(); oceans.Add(o); }

        int frames = 0;
        while (frames < MaxWaitFrames && oceans.Exists(o => !o.Fft.ReadbackIdle))
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            frames++;
        }
        if (frames >= MaxWaitFrames) GD.PushWarning($"GameQuit: ocean readbacks still pending after {frames} frames");
        GD.Print($"GameQuit: readbacks drained after {frames} frames");
        // Finalize unreachable C# wrappers (Variants, Godot objects) now, while the engine is alive. Left for later, a GC
        // during .NET shutdown runs Variant finalizers into the torn-down engine: the same 0xC0000005 at exit
        // (seen 2026-12-04 after the Tuning self-test, which creates thousands of short-lived Variants).
        System.GC.Collect();
        System.GC.WaitForPendingFinalizers();
        System.GC.Collect();
        tree.Quit(exitCode);
    }
}
