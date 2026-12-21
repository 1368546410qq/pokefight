using Godot;

namespace PokeFight.Client;

// Only layer 2 is reflected. The floor, HUD, weather and cast indicators never sample themselves.
internal sealed class PlanarReflection
{
    private readonly SubViewport _view = new()
    {
        Name = "Reflection",
        Size = new(512, 288),
        Disable3D = false,
        RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        PositionalShadowAtlasSize = 0
    };
    private readonly Godot.Environment _background = new()
    {
        BackgroundMode = Godot.Environment.BGMode.Color,
        AmbientLightSource = Godot.Environment.AmbientSource.Color,
        AmbientLightColor = Colors.White,
        AmbientLightEnergy = .65f
    };
    private readonly Camera3D _camera = new() { CullMask = 2, RotationDegrees = new(39, 0, 0) };
    public Color SkyColor { set => _background.BackgroundColor = value; }
    public PlanarReflection(Node3D root, Camera3D main, ShaderMaterial floor)
    {
        main.CullMask = 1;
        _camera.Environment = _background;
        root.AddChild(_view);
        _view.AddChild(_camera);
        floor.SetShaderParameter("mirror_tex", _view.GetTexture());
    }
    public void Follow(Camera3D main, bool enabled)
    {
        _view.RenderTargetUpdateMode = enabled ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        if (!enabled) return;
        _camera.Position = main.Position with { Y = -main.Position.Y };
        _camera.Fov = main.Fov;
    }
}
