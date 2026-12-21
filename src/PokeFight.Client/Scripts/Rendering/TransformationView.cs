using Godot;
using PokeFight.Core.Combat;

namespace PokeFight.Client;

internal sealed class TransformationView
{
    private readonly Node3D _crown = new() { RotationDegrees = new(-39, 0, 0), Visible = false };
    private readonly Sprite3D _crest = new() { PixelSize = .045f, TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest, Position = new(0, .28f, .24f) };
    private readonly StandardMaterial3D _gem = new() { Metallic = .46f, Roughness = .16f, EmissionEnabled = true };
    private readonly ShaderMaterial _burst = new() { Shader = GD.Load<Shader>("res://Shaders/evolution.gdshader") };
    private readonly MeshInstance3D _column;
    private readonly FighterView.Decal _aura;
    private readonly OmniLight3D _shine = new() { OmniRange = 4, LightEnergy = 0 };
    private string? _type;
    private float _started = -2;
    private bool _mega;
    public bool Crown => _crown.Visible;
    public bool Column => _column.Visible;
    public TransformationView(Node3D root)
    {
        _aura = new(root);
        _column = new()
        {
            Mesh = new QuadMesh { Size = new(4.8f, 6) },
            RotationDegrees = new(-39, 0, 0),
            MaterialOverride = _burst,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        root.AddChild(_column); root.AddChild(_shine); root.AddChild(_crown);
        _crown.AddChild(_crest);
        for (int i = -2; i <= 2; i++)
        {
            float size = i == 0 ? .83f : .41f;
            var jewel = new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = size * .47f, Height = size, RadialSegments = 6, Rings = 1 },
                Scale = new(1, 1, .48f),
                RotationDegrees = new(0, 15, -i * 16),
                Position = new(i * .245f, i == 0 ? .28f : .065f * i * i, 0),
                MaterialOverride = _gem,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _crown.AddChild(jewel);
        }
    }
    // Seven rows of five bits. A distinct silhouette keeps each crest readable without its color.
    private static Texture2D Crest(string type)
    {
        int[] rows = type switch
        {
            "Fire" => [4, 6, 14, 27, 31, 21, 14],
            "Water" => [4, 4, 14, 14, 31, 23, 14],
            "Grass" => [1, 7, 15, 29, 26, 12, 16],
            "Electric" => [3, 6, 12, 31, 6, 12, 8],
            "Ice" => [4, 21, 14, 31, 14, 21, 4],
            "Fighting" => [0, 10, 31, 31, 15, 14, 14],
            "Poison" => [14, 31, 21, 31, 14, 0, 14],
            "Ground" => [4, 10, 17, 0, 4, 10, 17],
            "Flying" => [0, 31, 30, 16, 28, 16, 16],
            "Psychic" => [14, 17, 21, 23, 16, 17, 14],
            "Bug" => [17, 10, 4, 31, 21, 21, 14],
            "Rock" => [6, 14, 27, 27, 19, 30, 0],
            "Ghost" => [14, 31, 21, 31, 31, 21, 1],
            "Dragon" => [9, 15, 30, 3, 23, 30, 8],
            "Dark" => [6, 12, 24, 24, 25, 15, 6],
            "Steel" => [14, 17, 21, 21, 21, 17, 14],
            "Fairy" => [0, 4, 14, 31, 14, 4, 0],
            _ => [0, 14, 17, 17, 17, 14, 0]
        };
        using var image = Image.CreateEmpty(7, 9, false, Image.Format.Rgba8);
        for (int y = 0; y < 7; y++) for (int x = 0; x < 5; x++) if ((rows[y] & (16 >> x)) != 0)
            image.FillRect(new Rect2I(x, y, 3, 3), new Color("192542"));
        for (int y = 0; y < 7; y++) for (int x = 0; x < 5; x++) if ((rows[y] & (16 >> x)) != 0)
            image.SetPixel(x + 1, y + 1, Colors.White);
        return ImageTexture.CreateFromImage(image);
    }
    public void Hide() { _started = -2; _column.Hide(); _crown.Hide(); _aura.Hide(); _shine.LightEnergy = 0; }
    public void Start(bool mega, float time) { _started = time; _mega = mega; _burst.SetShaderParameter("mega", mega); }
    public void Update(PokemonEntity u, ShaderMaterial sprite, Vector3 p, float height, float time, Vector3 footing)
    {
        string? type = u.Build.TeraType;
        if (_type != type)
        {
            _type = type;
            sprite.SetShaderParameter("tera_crystal_amount", type == null ? 0f : 1f);
            if (type != null)
            {
                Color hue = BattleHud.Element(type).Tint;
                sprite.SetShaderParameter("tera_tint", hue);
                _burst.SetShaderParameter("tint", hue);
                _gem.AlbedoColor = hue; _gem.Emission = hue * .45f;
                _crest.Texture = Crest(type);
            }
        }
        float age = time - _started;
        _crown.Visible = type != null && u.Hp > 0;
        _crown.Scale = Vector3.One * height * .53f;
        _crown.Position = p + new Vector3(0, .78f, -.63f) * (height * .92f + .04f * Mathf.Sin(time * 4));
        _column.Visible = age < 1.15f && u.Hp > 0;
        if (_column.Visible)
        {
            _column.Position = p + new Vector3(0, 2.12f, -1.45f);
            _burst.SetShaderParameter("phase", age / 1.15f);
        }
        float pulse = Mathf.Sin(time * 5);
        if (u.IsMega) _aura.Show(footing, 1.19f + .08f * pulse, new("e789ff"), 3); else _aura.Hide();
        _shine.LightColor = type != null ? _gem.AlbedoColor : new("bb80ff");
        _shine.Position = p + new Vector3(0, 1.55f, .65f);
        _shine.LightEnergy = (_column.Visible ? (_mega ? 1.6f : 1.3f) * Mathf.Sin(Mathf.Pi * age / 1.15f) : 0) + (type != null || u.IsMega ? .7f + .22f * pulse : 0);
    }
}
