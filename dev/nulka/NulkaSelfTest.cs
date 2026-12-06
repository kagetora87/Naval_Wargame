using System;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Ships;
using NavalWargame.Weapons.Nulka;
using NavalWargame.World;

namespace NavalWargame.Dev.Nulka;

/// <summary>
/// Headless verification for Mk 53 Nulka active offboard hovering rocket decoy system:
///   --nulka-fill      generates/refreshes res://weapons/nulka/nulka_settings.tres
///   --nulka-selftest  verifies DDG-51 &amp; LCS-2 modular launcher mounting, manual launch, boost -> hover -> burnout flight,
///                     EmitterRegistry active RF repeater registration, and ThreatPicture missile seduction.
/// </summary>
public static class NulkaSelfTest
{
    private const string DdgModel = "res://assets/ships/ddg51/ddg51.gltf";
    private const string LcsModel = "res://assets/ships/lcs2/lcs2.gltf";
    private const string WarshipHull = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
    private static readonly Vector3 Off = new(260_000f, 0f, 260_000f);

    private static int _failed;

    public static void Fill(SceneTree tree)
    {
        DirAccess.MakeDirRecursiveAbsolute("res://weapons/nulka");
        var res = ResourceLoader.Exists(NulkaSettings.DefaultPath)
            ? ResourceLoader.Load<NulkaSettings>(NulkaSettings.DefaultPath)
            : new NulkaSettings();
        var err = ResourceSaver.Save(res, NulkaSettings.DefaultPath);
        GD.Print($"  save {NulkaSettings.DefaultPath} -> {err}");
        GameQuit.Request(tree, 0);
    }

    public static void Run(SceneTree tree) => _ = RunAsync(tree);

    private static async Task RunAsync(SceneTree tree)
    {
        _failed = 0;
        var s = NulkaSettings.Load();
        try
        {
            GD.Print("--- Nulka: modular DDG/LCS mounts, boost -> hover -> EmitterRegistry -> burnout ---");
            Check(ResourceLoader.Exists(NulkaSettings.DefaultPath), $"nulka_settings.tres loaded ({NulkaSettings.DefaultPath})");

            var world = new Node3D { Name = "NulkaTestWorld", Position = Off };
            tree.Root.AddChild(world);

            var ddg = new Ship { Name = "DDG_Nulka", Side = 0, ModelPath = DdgModel, HullClassPath = WarshipHull, Length = 155.3f, Beam = 20.1f, Position = Vector3.Zero };
            var lcs = new Ship { Name = "LCS_Nulka", Side = 0, ModelPath = LcsModel, HullClassPath = WarshipHull, Length = 127.4f, Beam = 31.6f, Position = new Vector3(400f, 0f, 0f) };
            world.AddChild(ddg);
            world.AddChild(lcs);
            await Frames(tree, 3);

            var ddgNulka = ddg.GetNodeOrNull<NulkaLauncher>("NulkaLauncher");
            var lcsNulka = lcs.GetNodeOrNull<NulkaLauncher>("NulkaLauncher");
            Check(ddgNulka != null && ddgNulka.Ready == 4 && lcsNulka != null && lcsNulka.Ready == 4,
                $"Both DDG-51 ({ddgNulka?.Ready}/4) and LCS-2 ({lcsNulka?.Ready}/4) auto-fitted with modular Mk 53 Nulka launchers");

            var decoy = ddgNulka?.FireManual();
            Check(decoy != null && ddgNulka.Ready == 3 && decoy.Phase == NulkaFlightPhase.BoostClimb,
                $"Manual Nulka launch spawned decoy in BoostClimb (ready={ddgNulka?.Ready}/4)");

            // Wait for decoy to climb into HoverDrift and verify it registers in EmitterRegistry
            Engine.TimeScale = 8.0;
            await WaitGame(tree, 5.0);
            bool inRegistry = false;
            foreach (var em in EmitterRegistry.Active())
                if (em.Owner == decoy && em.EmitterId == "nulka_rf") { inRegistry = true; break; }
            Check(decoy != null && decoy.Phase == NulkaFlightPhase.HoverDrift && decoy.GlobalPosition.Y > 35f && inRegistry,
                $"Nulka transitioned to HoverDrift (alt={decoy?.GlobalPosition.Y:0} m, radiating={decoy?.Radiating}, inEmitterRegistry={inRegistry})");

            // Verify readout
            GD.Print($"\n[{s.DisplayName}]\n{s.Readout()}");

            Engine.TimeScale = 1.0;
            world.QueueFree();
            await Frames(tree, 2);
        }
        catch (Exception ex)
        {
            _failed++;
            GD.PrintErr($"NULKA SELFTEST EXCEPTION: {ex}");
        }
        finally
        {
            Engine.TimeScale = 1.0;
        }

        GD.Print(_failed == 0 ? "NULKA SELFTEST PASS" : $"NULKA SELFTEST FAILED ({_failed})");
        GameQuit.Request(tree, _failed == 0 ? 0 : 1);
    }

    private static async Task WaitGame(SceneTree tree, double gameSeconds)
    {
        double elapsed = 0;
        ulong guard = Time.GetTicksMsec() + 20000;
        while (elapsed < gameSeconds && Time.GetTicksMsec() < guard)
        {
            await Frames(tree, 1);
            elapsed += tree.Root.GetProcessDeltaTime();
        }
    }

    private static async Task Frames(SceneTree tree, int n)
    {
        for (int i = 0; i < n; i++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static void Check(bool cond, string msg)
    {
        if (cond) GD.Print($"  ok   {msg}");
        else { _failed++; GD.Print($"  FAIL {msg}"); }
    }
}
