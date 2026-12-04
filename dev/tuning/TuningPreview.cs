using Godot;

namespace NavalWargame.Dev.Tuning;

/// <summary>
/// Light scene for Tuning screen look captures in the cloud (the ocean scene is far too slow on a software GPU):
/// draws a game screenshot as the backdrop (TUNING_BACKDROP = image path) and lets the Tuning autoload do the
/// rest. `godot --path . res://dev/tuning/tuning_preview.tscn -- --tuning-capture tag`.
/// </summary>
public partial class TuningPreview : Node
{
    public override void _Ready()
    {
        string path = System.Environment.GetEnvironmentVariable("TUNING_BACKDROP") ?? "";
        var layer = new CanvasLayer { Layer = -1 };
        AddChild(layer);
        Control back = new ColorRect { Color = new Color("6E8FA8") };
        if (path.Length > 0 && Image.LoadFromFile(path) is { } img)
            back = new TextureRect { Texture = ImageTexture.CreateFromImage(img), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered };
        back.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(back);
    }
}
