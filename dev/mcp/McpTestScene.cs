using Godot;
using NavalWargame.CameraRig;

namespace NavalWargame.Dev.Mcp;

/// <summary>Tiny scene for testing the game bridge in the cloud without the ocean scene (which needs the full asset
/// import and runs at ~1 fps there): sun, sky, an RTS camera and a marker. Run: godot --path . res://dev/mcp/mcp_test.tscn.
/// See tools/GameMcp/test_bridge.py and docs/workflows/game-mcp.md.</summary>
public partial class McpTestScene : Node3D
{
    public override void _Ready()
    {
        var env = new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Sky, Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial() } } };
        AddChild(env);
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50, 30, 0) });
        AddChild(new MeshInstance3D { Name = "Marker", Mesh = new BoxMesh { Size = new Vector3(20, 10, 60) }, Position = new Vector3(0, 5, 0) });
        AddChild(new MeshInstance3D { Name = "Ground", Mesh = new PlaneMesh { Size = new Vector2(2000, 2000) } });
        var rig = new RtsCamera { Name = "RtsCamera" };
        AddChild(rig);
        rig.SetView(Vector3.Zero, 30f, 200f);
    }
}
