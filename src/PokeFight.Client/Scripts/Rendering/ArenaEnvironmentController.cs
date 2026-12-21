using System;
using Godot;
using PokeFight.Core.Combat;
using PokeFight.Core.Formulas;

namespace PokeFight.Client;

// Owns presentation only. Retarget from the visible blend even when weather changes midway.
internal sealed class ArenaEnvironmentController
{
    private readonly DirectionalLight3D _sun;
    private readonly Godot.Environment _sky;
    private readonly ShaderMaterial _ground;
    private readonly ShaderMaterial _filter = new() { Shader = GD.Load<Shader>("res://Shaders/atmosphere.gdshader") };
    private readonly ColorRect _screen;
    private readonly record struct Emitter(Weather Kind, GpuParticles3D Node, StandardMaterial3D Surface, Color Tint);
    private readonly Emitter[] _emitters;
    private readonly float[] _weights = new float[Enum.GetValues<Weather>().Length];
    private readonly float[] _start = new float[Enum.GetValues<Weather>().Length];
    private BattleWorld? _world;
    private Weather _target;
    private float _elapsed, _time, _room;
    private Vector4 _terrain, _terrainGoal;
    internal float Weight(Weather type) => _weights[(int)type];
    internal float Wetness { get; private set; }
    internal const float Transition = 1.5f;

    public ArenaEnvironmentController(Node3D root, DirectionalLight3D sun, Godot.Environment sky, ShaderMaterial ground)
    {
        _sun = sun; _sky = sky; _ground = ground;
        _screen = new ColorRect { Material = _filter, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        root.GetNode<CanvasLayer>("HUD").AddChild(_screen);
        _screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _emitters = [
            Particles(root,Weather.Rain,1800,new(-1,10,1),new(15,1,14),new(3,-22,0),.6f,new(.017f,.35f),new("b6e8ff89")),
            Particles(root,Weather.Snow,1250,new(-3,9,1),new(16,1,15),new(1.3f,-3,0),3.7f,new(.066f,.063f),new("f1fbffff")),
            Particles(root,Weather.Sandstorm,1450,new(-16,3,0),new(1,4,14),new(14,.5f,0),2.6f,new(.31f,.038f),new("ffcf78b2")),
            Particles(root,Weather.StrongWinds,400,new(-16,3,0),new(1,4,14),new(19,.1f,0),2,new(1.08f,.022f),new("d8fffca6"))
        ];
    }

    internal static GpuParticles3D Ambience(Node3D root, bool snow, bool sparks)
    {
        var e = snow ? Particles(root, Weather.Snow, 540, new(-4, 8, 0), new(16, 1, 14), new(2, -3, 0), 3.3f, new(.053f, .055f), new("def6ffcc")) :
            Particles(root, Weather.Clear, sparks ? 165 : 90, new(0, .15f, 0), new(11, .1f, 9), new(.34f, .82f, 0), 2.8f, new(.045f, .045f), sparks ? new("ff8f31") : new("fff778"));
        e.Node.Emitting = true;
        return e.Node;
    }

    private static Emitter Particles(Node3D root, Weather kind, int count, Vector3 at, Vector3 box, Vector3 velocity, float life, Vector2 size, Color tint)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            AlbedoColor = tint
        };
        var node = new GpuParticles3D
        {
            Name = kind.ToString(),
            Position = at,
            Amount = count,
            Lifetime = life,
            Preprocess = life,
            Emitting = false,
            Visible = false,
            FixedFps = 60,
            VisibilityAabb = new(new(-35, -16, -17), new(70, 34, 34)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            DrawPass1 = new QuadMesh { Size = size, Material = material },
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = box,
                Direction = velocity.Normalized(),
                Spread = kind == Weather.Snow ? 12 : 2,
                Gravity = Vector3.Zero,
                InitialVelocityMin = velocity.Length() * .88f,
                InitialVelocityMax = velocity.Length() * 1.12f,
                ScaleMin = .65f,
                ScaleMax = 1.3f
            }
        };
        root.AddChild(node);
        return new(kind, node, material, tint);
    }

    public void Bind(BattleWorld world)
    {
        if (_world != null)
        {
            _world.OnWeatherChanged -= ChangeWeather;
            _world.OnTerrainChanged -= ChangeTerrain;
        }
        _world = world;
        world.OnWeatherChanged += ChangeWeather;
        world.OnTerrainChanged += ChangeTerrain;
        Array.Clear(_weights);
        _terrain = Vector4.Zero; Wetness = _room = _time = 0;
        ChangeWeather(world.Weather);
        ChangeTerrain(world.Terrain);
        Update(0);
    }
    private void ChangeWeather(Weather type)
    {
        Array.Copy(_weights, _start, _weights.Length);
        _target = type;
        _elapsed = 0;
    }
    private void ChangeTerrain(Terrain type) => _terrainGoal = type switch
    {
        Terrain.Electric => new(1, 0, 0, 0),
        Terrain.Grassy => new(0, 1, 0, 0),
        Terrain.Misty => new(0, 0, 1, 0),
        Terrain.Psychic => new(0, 0, 0, 1),
        _ => Vector4.Zero
    };
    public void Update(float dt)
    {
        if (_world == null) return;
        _elapsed += dt; _time += dt;
        float t = Mathf.SmoothStep(0, Transition, _elapsed);
        for (int i = 0; i < _weights.Length; i++) _weights[i] = Mathf.Lerp(_start[i], i == (int)_target ? 1 : 0, t);
        float wet = Weight(Weather.Rain) + Weight(Weather.HeavyRain), snow = Weight(Weather.Snow);
        float sun = Weight(Weather.Sun) + Weight(Weather.HarshSun), dust = Weight(Weather.Sandstorm), wind = Weight(Weather.StrongWinds);
        foreach (var e in _emitters)
        {
            float strength = e.Kind == Weather.Rain ? wet : Weight(e.Kind);
            bool visible = strength > .001f;
            if (visible != e.Node.Visible) e.Node.Visible = e.Node.Emitting = visible;
            if (!visible) continue;
            e.Node.SpeedScale = dt == 0 ? 0 : 1;
            e.Surface.AlbedoColor = e.Tint with { A = e.Tint.A * strength };
        }
        var tint = Colors.White.Lerp(new("83afff"), wet).Lerp(new("b8dfff"), snow).Lerp(new("ffca8b"), dust)
            .Lerp(new("ffda90"), sun).Lerp(new("a1f4ea"), wind);
        _sun.LightColor *= tint;
        _sun.LightEnergy *= 1 - .49f * wet - .23f * snow - .34f * dust + .19f * sun;
        _sky.AmbientLightColor *= tint;
        _sky.BackgroundColor *= tint;
        float density = .012f * wet + .009f * snow + .020f * dust + .005f * wind;
        _sky.VolumetricFogEnabled = density > .00001f;
        _sky.VolumetricFogLength = 45;
        _sky.VolumetricFogDensity = density;
        _sky.VolumetricFogAlbedo = tint;
        _terrain = _terrain.Lerp(_terrainGoal, 1 - Mathf.Exp(-dt * 6));
        // Rain stops before the ground has dried. Strong sunlight evaporates puddles faster.
        Wetness = Mathf.Max(wet, Wetness - dt * (.12f + sun * .3f));
        _ground.SetShaderParameter("wetness", Wetness);
        _ground.SetShaderParameter("field", _terrain);
        _ground.SetShaderParameter("climate", new Vector4(wet, snow, dust, sun));
        _ground.SetShaderParameter("clock_sec", _time);

        _room = Mathf.MoveToward(_room, _world.TrickRoomTicks > 0 ? 1 : 0, dt * 2);
        _screen.Visible = _room > 0 || sun > .001f || dust > .001f || wind > .001f;
        if (!_screen.Visible) return;
        _filter.SetShaderParameter("strength", new Vector4(_room, sun, dust, wind));
        _filter.SetShaderParameter("clock_sec", _time);
    }
}
