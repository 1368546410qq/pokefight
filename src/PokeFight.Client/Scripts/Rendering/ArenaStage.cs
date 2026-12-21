using Godot;
using System;
using System.Collections.Generic;
using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Movement;

namespace PokeFight.Client;

internal sealed class ArenaStage
{
    public static readonly string[] Names = ["联盟道馆", "风铃溪", "熔岩洞窟", "极光冰湖", "沙漠遗迹", "海滨浮台"];
    public static readonly string[] Times = ["正午", "深夜", "黎明", "黄昏", "循环"];
    public ArenaId Map { get; private set; }
    public DayPhase Time { get; set; }
    public bool Night => Time == DayPhase.Night;
    public string Name => Names[(int)Map];
    public string TimeLabel => Times[(int)Time];
    public string PhaseLabel => Time == DayPhase.Cycle ? Times[(int)NearestPhase()] : TimeLabel;
    public ArenaEnvironmentController Climate { get; }
    private readonly Node3D _root;
    private readonly DirectionalLight3D _sun;
    private readonly Camera3D _camera;
    private readonly CameraAttributesPractical _lens = new() { DofBlurNearTransition = 5, DofBlurFarTransition = 6, DofBlurAmount = .09f };
    private readonly ProceduralSkyMaterial _dome = new();
    private readonly Godot.Environment _sky = new()
    {
        BackgroundMode = Godot.Environment.BGMode.Sky,
        AmbientLightSource = Godot.Environment.AmbientSource.Color,
        ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled,
        GlowEnabled = true,
        GlowIntensity = .42f
    };
    private readonly ShaderMaterial _floor = new() { Shader = GD.Load<Shader>("res://Shaders/arena_surface.gdshader") };
    private readonly PlanarReflection _mirror;
    private readonly List<OmniLight3D> _lamps = [];
    private Node3D? _venue;
    private GpuParticles3D? _ambient;
    private BattleWorld _world = null!;
    private readonly Curve _daylight = new();
    private float _phase;
    private bool _focus;
    public bool Focus
    {
        get => _focus;
        set => _lens.DofBlurFarEnabled = _lens.DofBlurNearEnabled = _focus = value;
    }

    public ArenaStage(Node3D root, Camera3D camera)
    {
        _root = root;
        _camera = camera;
        _camera.Attributes = _lens;
        Focus = true;
        _sun = root.GetNode<DirectionalLight3D>("Sun");
        _sky.Sky = new Sky { SkyMaterial = _dome, RadianceSize = Sky.RadianceSizeEnum.Size64 };
        root.AddChild(new WorldEnvironment { Environment = _sky });
        _mirror = new(root, camera, _floor);
        Climate = new(root, _sun, _sky, _floor);
        _daylight.AddPoint(new(0, .46f), 0, 3);
        _daylight.AddPoint(new(.25f, 1));
        _daylight.AddPoint(new(.5f, .39f), -3, -3);
        _daylight.AddPoint(new(.75f, 0));
        _daylight.AddPoint(new(1, .46f), 3, 0);
    }

    public void Bind(BattleWorld world, ArenaId map, DayPhase time)
    {
        _world = world;
        Time = time;
        _phase = TargetPhase();
        if (_venue == null || Map != map)
        {
            Map = map;
            _venue?.Free();
            _lamps.Clear();
            _venue = GD.Load<PackedScene>($"res://Scenes/Arenas/{map}.tscn").Instantiate<Node3D>();
            _root.AddChild(_venue);
            foreach (var child in _venue.GetChildren()) if (child is OmniLight3D lamp) _lamps.Add(lamp);
            _venue.GetNode<MeshInstance3D>("Floor").MaterialOverride = _floor;
            _floor.SetShaderParameter("venue", (int)map);
            new ArenaScenery().Populate(_venue, map);
            _ambient = map is ArenaId.Glacier or ArenaId.Creek or ArenaId.Caldera
                ? ArenaEnvironmentController.Ambience(_venue, map == ArenaId.Glacier, map == ArenaId.Caldera) : null;
        }
        Climate.Bind(world);
    }

    // A two-minute cycle uses simulation time, including during fast-forward and pauses.
    private float TargetPhase() => Time switch
    {
        DayPhase.Cycle => _world.ActiveTicks % (120 * BattleWorld.TickRate) / (120f * BattleWorld.TickRate),
        DayPhase.Noon => .25f,
        DayPhase.Dusk => .5f,
        DayPhase.Night => .75f,
        _ => 0
    };
    private DayPhase NearestPhase() => _phase switch
    {
        < .125f or >= .875f => DayPhase.Dawn,
        < .375f => DayPhase.Noon,
        < .625f => DayPhase.Dusk,
        _ => DayPhase.Night
    };
    private void Light(float dt)
    {
        float t = TargetPhase();
        float difference = Mathf.PosMod(t - _phase + .5f, 1) - .5f;
        _phase = Time == DayPhase.Cycle ? t : Mathf.PosMod(_phase + Mathf.Clamp(difference, -dt * .29f, dt * .29f), 1);
        float day = _daylight.SampleBaked(_phase), dark = 1 - Mathf.SmoothStep(.03f, .57f, day);
        float warm = 1 - Mathf.SmoothStep(.06f, .48f, Mathf.Abs(day - .45f));
        float west = .5f - .5f * Mathf.Cos(_phase * Mathf.Tau);
        bool cave = Map == ArenaId.Caldera;
        _sun.RotationDegrees = new(-17 - day * day * 41, -88 + west * 159, 0);
        _sun.ShadowBlur = 1.6f - day * .78f;
        _sun.LightColor = new Color("9dbafa").Lerp(new("fff4dd"), day).Lerp(new Color("ffbc85").Lerp(new("ff8053"), west), warm);
        _sun.LightEnergy = (.43f + day) * (cave ? .52f : 1);
        _sky.AmbientLightColor = new Color("8695cb").Lerp(new("e8f6ff"), day).Lerp(new("ffb1ab"), warm * .44f);
        _sky.AmbientLightEnergy = (.49f + day * .13f) * (cave ? .7f : 1);
        _sky.BackgroundColor = new Color("212e69").Lerp(new("76cbff"), day).Lerp(new Color("ffbf91").Lerp(new("f47673"), west), warm);
        Climate.Update(dt);
        var horizon = _sky.BackgroundColor;
        if (Map == ArenaId.Glacier) horizon = horizon.Lerp(new("459ad9"), .63f * warm);
        _dome.SkyHorizonColor = _dome.GroundHorizonColor = horizon;
        _dome.SkyTopColor = horizon.Lerp(new("213075"), .53f);
        foreach (var lamp in _lamps) lamp.LightEnergy = cave ? 3.6f + dark * 2.2f : .12f + dark * 4.1f;
        if (_ambient != null)
        {
            _ambient.Visible = Map == ArenaId.Creek ? dark > .34f : Map != ArenaId.Glacier || _world.Weather == Core.Formulas.Weather.Clear;
            _ambient.SpeedScale = dt == 0 ? 0 : 1;
        }
        _floor.SetShaderParameter("night", dark);
        _mirror.SkyColor = horizon;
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
        Light(dt);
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
        _mirror.Follow(_camera, Map is not (ArenaId.Caldera or ArenaId.Ruins) ||
            Climate.Wetness > 0);
        _lens.DofBlurFarDistance = distance + 3.5f + span.Z * .4f;
        _lens.DofBlurNearDistance = distance - 3.7f - span.Z * .4f;
    }
}
