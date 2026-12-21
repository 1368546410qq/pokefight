using Godot;
using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Skills;

namespace PokeFight.Client;

// Drive animation from the battle clock so that pausing and replay speed apply to the whole effect.
internal sealed class PowerView
{
    private readonly Node3D _root = new() { Visible = false };
    private readonly Node3D[] _clouds = new Node3D[3];
    private readonly OmniLight3D _red = new() { LightColor = new("ff1749"), OmniRange = 7 };
    private readonly FighterView.Decal _wave;
    public bool Visible => _root.Visible;
    public PowerView(Node3D scene)
    {
        scene.AddChild(_root); _root.AddChild(_red); _wave = new(_root);
        var material = new StandardMaterial3D { AlbedoColor = new("840e39"), EmissionEnabled = true, Emission = new("5f0529"), Roughness = .9f };
        var edge = new StandardMaterial3D { AlbedoColor = new("ff4164"), EmissionEnabled = true, Emission = new("ec154a") };
        var puff = new SphereMesh { RadialSegments = 8, Rings = 3, Radius = .5f, Height = 1 };
        for (int i = 0; i < _clouds.Length; i++)
        {
            var cloud = _clouds[i] = new Node3D(); _root.AddChild(cloud);
            for (int j = -2; j <= 2; j++)
            {
                float h = .7f - .19f * Mathf.Abs(j);
                cloud.AddChild(new MeshInstance3D
                {
                    Mesh = puff,
                    MaterialOverride = material,
                    Scale = new(.73f, h, .6f),
                    Position = new(j * .31f, h * .3f, 0),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
            }
            cloud.AddChild(new MeshInstance3D { Mesh = puff, MaterialOverride = edge, Scale = new(1.7f, .125f, .55f), Position = new(0, -.075f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
    }
    public void Hide() => _root.Hide();
    public void Update(PokemonEntity u, Vector3 p, float time, Vector3 footing)
    {
        _root.Visible = u.IsDynamaxed;
        if (!_root.Visible) return;
        float age = (BattleWorld.DynamaxDuration - u.DynamaxTicks) / 60f;
        float pulse = Mathf.Sin(time * 6);
        _red.Position = p + new Vector3(0, 2.4f, 1); _red.LightEnergy = 2.1f + .5f * pulse;
        for (int i = 0; i < 3; i++)
        {
            float angle = time * 1.6f + i * Mathf.Tau / 3;
            var cloud = _clouds[i];
            cloud.Position = p + new Vector3(2.2f * Mathf.Cos(angle), 5.23f + .15f * Mathf.Sin(angle * 3 + time), -1.3f + Mathf.Sin(angle) * 1.02f);
            cloud.RotationDegrees = new(-39, 0, Mathf.Sin(angle) * 9);
        }
        float radius = age < .85f ? 1 + age * 8 : 2.65f + .18f * pulse;
        _wave.Show(footing, radius, new("ff3060"), age < .85f ? 4 : 3);
    }
}

internal partial class BattleHud
{
    private BattleWorld? _powerWorld;
    private long _release;
    private int _caster;
    private string _title = "";
    private float Phase => Game.World == _powerWorld ? Mathf.Clamp((Game.World.Tick - _release) / 52f, 0, 1) : 1;
    public float Zoom => 1 - Mathf.SmoothStep(.14f, 1, Phase);
    private void StartFinisher(SkillEvent e)
    {
        _powerWorld = Game.World; _release = Game.World.Tick; _caster = e.Slot;
        _title = PowerName(e.MoveId) ?? (Game.World.Units[e.Slot].Skills.Cast is { } cast ? MoveName(cast.Move) : e.MoveId);
    }
    private void DrawFinisher()
    {
        float t = Phase;
        if (t >= 1) return;
        float fade = 1 - t * t;
        var center = Screen(Game.DisplayPoint(_caster) + Vector3.Up);
        Box(0, 0, 1280, 720, new Color(1, .63f, .14f, .16f * (1 - t)));
        for (int i = 0; i < 100; i++)
        {
            var dir = Vector2.FromAngle(i * 2.4f);
            float speed = 460 + (i * 79) % 620;
            var at = center + dir * (56 + speed * (t + .04f));
            float size = i % 5 == 0 ? 9 : 5;
            var color = (i % 3 == 0 ? Colors.White : Gold) with { A = fade };
            for (int n = 0; n < 4; n++)
            {
                var pos = at - dir * n * size;
                Box(Mathf.Round(pos.X), Mathf.Round(pos.Y), size, size, color with { A = fade * (1 - .23f * n) });
            }
        }
        var gold = Gold with { A = fade };
        Vector2[] path = [new(-58, -53), new(65, -53), new(-65, 53), new(58, 53)];
        for (int j = 1; j < path.Length; j++)
        {
            var a = center + path[j - 1] * (1 + t); var b = center + path[j] * (1 + t);
            DrawLine(a, b, gold, 15 * (1 - t)); DrawLine(a, b, Colors.White with { A = fade }, 6 * (1 - t));
        }
        Box(395, 494, 490, 57, Ink with { A = .85f * fade });
        Box(395, 494, 490, 3, gold); Box(395, 548, 490, 3, gold);
        Text("Z    /    " + _title, 640, 532, 26, gold, true);
    }
}
