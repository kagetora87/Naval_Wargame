using System.Collections.Generic;
using Godot;

namespace NavalWargame.World;

/// <summary>
/// Builds the terrain's texture arrays from the Poly Haven CC0 sets in assets/textures/terrain
/// (BC7-compressed on import): albedo (2K), normal (1K, OpenGL) and packed (1K: R roughness,
/// G ambient occlusion, B height for height blending). Layer order matches terrain.gdshader.
/// </summary>
public static class TerrainTextures
{
    public static readonly string[] Layers = { "cliff", "scree", "grass", "drygrass", "dirt", "sand", "wetrock", "asphalt" };

    private static Texture2DArray _albedo, _normal, _packed;

    private static Texture2DArray Build(string kind)
    {
        var images = new Godot.Collections.Array<Image>();
        foreach (string l in Layers)
        {
            var tex = GD.Load<Texture2D>($"res://assets/textures/terrain/{l}/{l}_{kind}.jpg");
            images.Add(tex.GetImage());
        }
        var arr = new Texture2DArray();
        Error e = arr.CreateFromImages(images);
        if (e != Error.Ok) GD.PushError($"terrain texture array {kind}: {e} ({images[0].GetFormat()})");
        return arr;
    }

    private static void Ensure()
    {
        _albedo ??= Build("albedo");
        _normal ??= Build("normal");
        _packed ??= Build("packed");
    }

    public static void Apply(ShaderMaterial m)
    {
        Ensure();
        m.SetShaderParameter("layer_albedo", _albedo);
        m.SetShaderParameter("layer_normal", _normal);
        m.SetShaderParameter("layer_packed", _packed);
    }

    public static void ApplyRoad(ShaderMaterial m) => Apply(m);
}
