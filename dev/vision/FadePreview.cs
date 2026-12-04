using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;

namespace NavalWargame.Dev.Vision;

/// <summary>
/// Light scene for checking the fog of war fade on a real ship model without the ocean (which is too slow for the
/// cloud's software GPU): `godot --path . res://dev/vision/fade_preview.tscn -- --fade-capture <tag>`. A ship on a flat
/// blue plane, held at FADE (default 0.5) of its fade; writes captures/<tag>_side.png, _close.png and _far.png (far LOD) and quits.
/// </summary>
public partial class FadePreview : Node3D
{
    public override async void _Ready()
    {
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "fade";
        float shown = float.TryParse(System.Environment.GetEnvironmentVariable("FADE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : 0.5f;
        AddChild(new WorldEnvironment { Environment = new Environment { BackgroundMode = Environment.BGMode.Color, BackgroundColor = new Color(0.55f, 0.7f, 0.9f), AmbientLightSource = Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = 0.6f } });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50f, 30f, 0f) });
        // the "sea": a flat transparent plane drawn before everything, like the ocean (render priority -1)
        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(4000f, 4000f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.05f, 0.2f, 0.5f, 0.98f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, RenderPriority = -1 },
        });
        var ship = new Ship
        {
            Name = "Lcs2", Side = 1, Speed = 0f, Length = 127.4f, Beam = 22f, Draft = 4.5f,
            ModelPath = "res://assets/ships/lcs2/lcs2.gltf", VisionPath = "res://ships/vision/classes/lcs2_vision.tres",
        };
        AddChild(ship);
        var cam = new Camera3D { Fov = 45f, Far = 20000f };
        AddChild(cam);
        cam.MakeCurrent();
        for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        ShipVision.For(ship).ForceShown = shown;
        foreach (var (name, from, at) in new[] { ("side", new Vector3(120f, 45f, -70f), new Vector3(0f, 8f, 0f)), ("close", new Vector3(45f, 14f, -25f), new Vector3(0f, 12f, 5f)),
                     ("far", new Vector3(420f, 420f, -250f), new Vector3(0f, 8f, 0f)) })
        {
            cam.Position = from;
            cam.LookAt(at);
            for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GetViewport().GetTexture().GetImage().SavePng($"res://captures/{tag}_{name}.png");
            GD.Print($"captured {tag}_{name} at drawn {shown:0.00}");
        }
        NavalWargame.World.GameQuit.Request(GetTree());
    }
}
