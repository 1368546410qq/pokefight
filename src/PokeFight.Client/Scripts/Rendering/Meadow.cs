using Godot;
using System;
using System.Collections.Generic;
using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Skills;

namespace PokeFight.Client;

// The creek and bridge are fordable. Solid scenery stays outside the Core arena.
internal sealed class Meadow
{
    public ArenaEnvironmentController Climate { get; }
    private readonly Node3D _root;
    private readonly DirectionalLight3D _sun;
    private readonly Camera3D _camera;
    private readonly CameraAttributesPractical _lens = new() { DofBlurNearTransition = 5, DofBlurFarTransition = 6, DofBlurAmount = .09f };
    private readonly Godot.Environment _sky = new()
    {
        BackgroundMode = Godot.Environment.BGMode.Color,
        BackgroundColor = new("92d9ed"),
        AmbientLightSource = Godot.Environment.AmbientSource.Color,
        SsrEnabled = true,
        SsrMaxSteps = 24,
        GlowEnabled = true,
        GlowIntensity = .42f
    };
    private readonly List<OmniLight3D> _lanterns = [];
    private readonly List<(Transform3D Transform, Color Tint)> _blocks = [];
    private readonly Random _random = new(281);
    private float _night;
    private bool _focus = true;
    public bool Night { get; set; }
    public bool Focus
    {
        get => _focus;
        set => _lens.DofBlurFarEnabled = _lens.DofBlurNearEnabled = _focus = value;
    }
    private float Rand(float a, float b) => Mathf.Lerp(a, b, _random.NextSingle());
    public Meadow(Node3D root, Camera3D camera)
    {
        _root = root;
        _camera = camera;
        _camera.Attributes = _lens;
        Focus = true;
        _sun = root.GetNode<DirectionalLight3D>("Sun");
        root.AddChild(new WorldEnvironment { Environment = _sky });
        var ground = Plane("meadow", new(90, 90), 0, 0);
        var water = Plane("creek", new(90, 7), .022f, -5.35f);
        Climate = new(root, _sun, _sky, ground, water);
        Populate();
        var mesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = new BoxMesh
            {
                Material = new StandardMaterial3D
                {
                    VertexColorUseAsAlbedo = true,
                    Roughness = .98f
                }
            },
            InstanceCount = _blocks.Count
        };
        for (int i = 0; i < _blocks.Count; i++)
        {
            mesh.SetInstanceTransform(i, _blocks[i].Transform);
            mesh.SetInstanceColor(i, _blocks[i].Tint.SrgbToLinear());
        }
        root.AddChild(new MultiMeshInstance3D { Multimesh = mesh });
        _blocks.Clear();
    }

    private ShaderMaterial Plane(string shader, Vector2 size, float y, float z)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>($"res://Shaders/{shader}.gdshader") };
        _root.AddChild(new MeshInstance3D
        {
            Position = new(0, y, z),
            Mesh = new PlaneMesh { Size = size },
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        return material;
    }

    private void Block(float x, float y, float z, float w, float h, float d, string color, float angle = 0) =>
        _blocks.Add((new(new Basis(Vector3.Up, angle) * Basis.FromScale(new(w, h, d)), new(x, y, z)), new(color)));

    private void Tree(float x, float z, float size)
    {
        Block(x, size * .3f, z, .34f * size, size, .35f * size, "734531");
        string[] palette = _random.Next(4) switch
        {
            0 => ["884342", "c45b37", "ee8642", "ffc356"],
            1 => ["174946", "1c7351", "43a45a", "8fc94a"],
            _ => ["173c41", "166057", "288365", "53ad58"]
        };
        for (int j = 0; j < 4; j++)
        {
            float span = size * (1.65f - .32f * j);
            float y = size * (.89f + j * .44f);
            Block(x, y, z, span, .58f * size, span * .62f, palette[j]);
            Block(x, y, z, span * .62f, .6f * size, span, palette[j]);
        }
    }

    private void Populate()
    {
        for (int i = 0; i < 185; i++)
        {
            float x = Rand(-23, 23), z = Rand(-24, 20);
            if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) > 11.2f) Tree(x, z, z > 10 && Mathf.Abs(x) < 12 ? .62f : Rand(.85f, 2.25f));
        }
        for (int side = -1; side <= 1; side += 2)
            for (int i = -9; i <= 9; i += 2)
            {
                Block(i, .43f, side * 10.3f, .18f, .95f, .18f, "956141");
                Block(side * 10.3f, .43f, i, .18f, .95f, .18f, "956141");
                Block(i + 1, .59f, side * 10.3f, 2, .16f, .12f, "bd8645");
                Block(side * 10.3f, .59f, i + 1, .12f, .16f, 2, "bd8645");
            }
        for (int i = 0; i < 120; i++)
        {
            float x = Rand(-18, 18), z = -5.35f - 1.2f * Mathf.Sin(x * .42f) - .38f * Mathf.Sin(x * .95f);
            if (Mathf.Abs(x + 3.6f) < 1.35f) continue;
            z += Rand(1.08f, 1.48f) * (i % 2 == 0 ? -1 : 1);
            float s = Rand(.08f, .38f);
            Block(x, .045f, z, s * 1.5f, s * .68f, s, i % 3 == 0 ? "aaa997" : "708385", Rand(0, 1));
        }
        for (int i = 0; i < 13; i++)
            Block(-3.6f, .085f, -6.05f + i * .30f, 2.2f, .135f, .275f, i % 2 == 0 ? "bc7d42" : "d69c51");
        foreach (float x in new[] { -4.58f, -2.62f })
        {
            Block(x, .27f, -4.25f, .11f, .13f, 4.05f, "764433");
            foreach (float z in new[] { -6.05f, -2.45f })
            {
                Block(x, .39f, z, .24f, .8f, .24f, "784539");
                Block(x, .89f, z, .31f, .31f, .31f, "ffe992");
                Block(x, 1.1f, z, .42f, .12f, .42f, "414454");
                var lamp = new OmniLight3D { Position = new(x, 1, z), LightColor = new("ffac48"), OmniRange = 3.6f };
                _lanterns.Add(lamp);
                _root.AddChild(lamp);
            }
        }
        string[] colors = ["fff9cd", "ffb52d", "fff9e1", "ff7886", "cd9cff"];
        for (int i = 0; i < 1050; i++)
        {
            float x = Rand(-15, 15), z = Rand(-13, 14);
            if (Mathf.Abs(z + 5.35f + 1.2f * Mathf.Sin(x * .42f) + .38f * Mathf.Sin(x * .95f)) < 1.4f) continue;
            bool inside = x * x + z * z < 26;
            if (inside && i % 5 != 0) continue;
            float h = inside ? .07f : Rand(.10f, .24f);
            Block(x, h * .5f, z, .055f, h, .065f, "49823d");
            Block(x + .075f, h * .33f, z, .084f, h * .65f, .065f, "94c84e");
            if (i % 3 == 0 && !inside) Block(x, h, z, .115f, .09f, .12f, colors[i % 5]);
        }
    }

    public (Vector3 Focus, float Distance)? FreeView { get; private set; }

    public void Pan(Vector3 offset, float zoom)
    {
        var (focus, distance) = FreeView ?? (_camera.Position - ViewAxis * _distance, _distance);
        focus += offset;
        focus.X = Mathf.Clamp(focus.X, -10, 10);
        focus.Z = Mathf.Clamp(focus.Z, -10, 10);
        FreeView = (focus, Mathf.Clamp(distance + zoom, 7, 50));
    }
    private float _distance = 16.8f;
    private static readonly Vector3 ViewAxis = new(0, .62932f, .77715f);
    public float Finisher { get; set; }
    public bool Giant { get; set; }
    public void Update(Vector3 a, Vector3 b, float dt, bool reset = false, bool doubles = false)
    {
        _night = Mathf.MoveToward(_night, Night ? 1 : 0, dt * .6f);
        _sun.RotationDegrees = new(Mathf.Lerp(-50, -24, _night), -38, 0);
        _sun.LightColor = new Color("fff0cb").Lerp(new("9baaf9"), _night);
        _sun.LightEnergy = Mathf.Lerp(1.35f, .43f, _night);
        _sky.AmbientLightColor = new Color("dfedff").Lerp(new("6474ad"), _night);
        _sky.AmbientLightEnergy = Mathf.Lerp(.62f, .46f, _night);
        _sky.BackgroundColor = new Color("9ce8ff").Lerp(new("282d73"), _night);
        Climate.Update(dt);
        foreach (var lamp in _lanterns) lamp.LightEnergy = .15f + _night * 4;
        var span = (a - b).Abs();
        var focus = (a + b) * .5f + Vector3.Up * .5f;
        float distance = Mathf.Max(16.8f, Mathf.Max(span.X * 1.13f + 5, span.Z * 1.95f + span.Y * 1.8f + 9));
        if (doubles) distance = Mathf.Max(distance, Mathf.Max(span.X * 1.45f + 7, span.Z * 2.14f + span.Y * 1.8f + 10));
        if (!reset && Giant) { focus += Vector3.Up * 1.35f; distance += 4.2f; }
        if (!reset && Finisher > 0)
        {
            distance *= 1 - .19f * Finisher;
            _sun.LightColor = _sun.LightColor.Lerp(new("ffb340"), Finisher * .75f);
            _sun.LightEnergy += Finisher * .68f;
        }
        if (reset) FreeView = null;
        if (FreeView is { } camera) (focus, distance) = camera;
        _distance = distance;
        var desired = focus + distance * ViewAxis;
        _camera.Position = reset || FreeView != null ? desired : _camera.Position.Lerp(desired, 1 - Mathf.Exp(-dt * 7));
        _camera.RotationDegrees = new(-39, 0, 0);
        _lens.DofBlurFarDistance = distance + 3.5f + span.Z * .4f;
        _lens.DofBlurNearDistance = distance - 3.7f - span.Z * .4f;
    }
}
