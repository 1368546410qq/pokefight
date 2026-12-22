using PokeFight.Core.Combat.Switching;
using Godot;
using PokeFight.Core.Formulas;
using System;
using System.Collections.Generic;
using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Skills;

namespace PokeFight.Client;

internal sealed class FighterView
{
    private readonly MeshInstance3D _body, _reflection;
    private readonly ShaderMaterial _material;
    private readonly OmniLight3D _light;
    private readonly Decal _marker, _wheel, _shadow, _guard, _wind;
    private string? _spriteId;
    internal PowerView PowerView { get; }
    internal TransformationView Transformation { get; }
    internal string? SpriteId => _spriteId;
    private readonly SpriteClip[] _clips = new SpriteClip[4];
    private readonly Color _color;
    private Texture2D? _last;
    private Vector3 _previous;
    private float _stride;
    public void Hide()
    {
        Transformation.Hide(); PowerView.Hide();
        ResetImpact();
        _body.Visible = _reflection.Visible = false;
        _light.LightEnergy = 0;
        _marker.Hide(); _wheel.Hide(); _shadow.Hide(); _guard.Hide(); _wind.Hide();
    }
    public bool External => _clips[0].External;
    private PokemonEntity? _unit;
    public void Bind(AssetManifest assets, PokemonEntity unit)
    {
        if (_unit == unit && _spriteId == unit.SpriteId()) return;
        if (_unit != null) Transformation.Hide();
        _spriteId = unit.SpriteId();
        _unit = unit;
        ResetImpact();
        var species = unit.Build.Species;
        foreach (var state in Enum.GetValues<AnimState>())
            _clips[(int)state] = assets.BattleSprite(species, _spriteId, state);
    }
    private float Flash, Power, _hold, _kick;
    private Vector3 _away, _anchor;
    private Color _glow;
    private float _pose;
    private void ResetImpact() => Flash = Power = _hold = _kick = 0;
    public void Light(Color tint, float amount)
    {
        _glow = tint;
        Power = Mathf.Max(Power, amount);
    }
    public void Impact(Vector3 point, Vector3 direction, float pause, float strength, bool reduced)
    {
        Flash = reduced ? .32f : 1;
        _hold = reduced ? 0 : pause;
        _anchor = point;
        _away = direction.Normalized() * Mathf.Min(.34f, .18f * strength) * (reduced ? .35f : 1);
        _kick = 1;
    }
    public FighterView(Node3D root, AssetManifest assets, PokemonEntity unit, Color tint)
    {
        Transformation = new(root); PowerView = new(root);
        _color = tint;
        Bind(assets, unit);
        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/hd2d_sprite.gdshader") };
        _body = new MeshInstance3D
        {
            Visible = false,
            Mesh = new QuadMesh(),
            MaterialOverride = _material,
            RotationDegrees = new(-39, 0, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.DoubleSided
        };
        root.AddChild(_body);
        // Upright proxy keeps a tilted camera-facing sprite from going edge-on below the plane.
        _reflection = new MeshInstance3D
        {
            Visible = false,
            Layers = 2,
            Mesh = _body.Mesh,
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        root.AddChild(_reflection);
        _light = new OmniLight3D { OmniRange = 4.2f, LightEnergy = 0 };
        root.AddChild(_light);
        _shadow = new(root);
        _marker = new(root);
        _guard = new(root);
        _wind = new(root);
        _wheel = new(root);
    }

    public void Update(PokemonEntity unit, PokemonEntity rival, float time, float dt, SwitchManager team, SideConditions side, Vector3 p, bool predictedDodge, int slot, BattleWorld world)
    {
        if (unit.Skills.Vanished) { Hide(); return; }
        _body.Visible = true;
        if (_hold > 0) { _hold -= dt; p = _anchor; time = _pose; }
        else
        {
            _pose = time;
            _kick = Mathf.Max(0, _kick - dt * 5);
            p += _away * (Mathf.Sin((1 - _kick) * 4.5f) * _kick);
        }
        var cast = unit.Skills.Cast;
        bool counter = unit.Skills.CounterTicks > 0, guard = unit.Skills.ShieldTicks > 0;
        Flash = Mathf.Max(0, Flash - dt * 9);
        Power = Mathf.Max(0, Power - dt * 7);
        _stride = p.DistanceSquaredTo(_previous) > .00001f ? .07f : _stride - dt;
        bool moving = _stride > 0;
        _previous = p;
        var anim = Flash > .1f ? AnimState.Hit : cast != null ? AnimState.Cast : moving ? AnimState.Move : AnimState.Idle;
        var clip = _clips[(int)anim];
        var image = clip.Frames[(int)(time * clip.Fps) % clip.Frames.Length];
        if (image != _last)
        {
            _material.SetShaderParameter("sprite", image);
            _last = image;
        }
        float bob = Mathf.Abs(Mathf.Sin(time * (moving ? 13 : 3))) * (moving ? .15f : .042f);
        float h = unit.Hp <= 0 ? .18f : 1.87f + bob;
        float progress = team.Remaining / (float)SwitchManager.TransitionTicks;
        float red = team.Phase switch { SwitchPhase.Recalling => 1 - progress, SwitchPhase.Deploying => progress, _ => 0 };
        float scale = unit.IsDynamaxed ? 2.6f : 1f;
        h *= scale * (1 - .78f * red);
        float squash = _kick * _kick * .11f;
        _body.Scale = new(h * image.GetWidth() / image.GetHeight() * (1 + squash), h * (1 - squash), 1);
        _body.Position = p + new Vector3(0, h * .39f + .07f + bob, -h * .315f);
        _reflection.Visible = true;
        _reflection.Scale = new(_body.Scale.X, h * 1.22f, 1);
        _reflection.Position = p + Vector3.Up * (h * .61f + .07f + bob);
        var footing = p with { Y = world.GroundHeight(unit) * .001f };
        PowerView.Update(unit, p, time, footing);
        Transformation.Update(unit, _material, p, h, time, footing);
        _material.SetShaderParameter("facing", (rival.Position.X >= unit.Position.X ? 1f : -1f) * (clip.External ? -1 : 1));
        _material.SetShaderParameter("flash_white", Flash);
        Color status = unit.Build.Status switch
        {
            MajorStatus.Burn => new("ff8667"),
            MajorStatus.Paralysis => new("ffcf57"),
            MajorStatus.Freeze => new("83efff"),
            MajorStatus.Poison or MajorStatus.Toxic => new("df8bff"),
            MajorStatus.Sleep => new("9fafff"),
            _ => Colors.White
        };
        _material.SetShaderParameter("status_tint", status.Lerp(new Color("ff3737"), red));
        if (side.WideGuard + side.QuickGuard > 0) _guard.Show(footing, 1.68f, side.WideGuard > 0 ? new("54ebff") : new("ffcb66"), 3);
        else if (unit.HelpingTicks > 0 || unit.Skills.FollowMeTicks > 0) _guard.Show(footing, 1.3f + .1f * Mathf.Sin(time * 7), unit.HelpingTicks > 0 ? new("ffe273") : new("ff86de"), 4);
        else if (side.AuroraVeil + side.LightScreen + side.Reflect > 0)
            _guard.Show(footing, 1.42f + .05f * Mathf.Sin(time * 3), side.AuroraVeil > 0 ? new("7cffe0") : side.Reflect > 0 ? new("ffab8a") : new("a2caff"), 3);
        else _guard.Hide();
        if (side.Tailwind > 0) _wind.Show(footing, 1.7f, new("9bffec"), 6, progress: time);
        else _wind.Hide();
        var tint = counter ? new Color("e171ff") : guard ? new Color("59ff92") : unit.IsInvulnerable || predictedDodge ? Colors.White : _color;
        bool channeling = team.Bag.Remaining > 0 && team.Bag.User == slot;
        if (channeling) tint = team.Bag.ActiveItem.Revives() ? new("ffd559") : new("58ffb1");
        _light.Position = p + new Vector3(0, 1.25f, .45f);
        _light.LightColor = tint.Lerp(Colors.Red, red).Lerp(_glow, Mathf.Min(1, Power * 2));
        _light.LightEnergy = red * 4 + Power * 3 + (channeling ? 2f : 0f) + (counter || guard ? 1.7f : 0);
        _shadow.Show(footing, .91f * scale, new("111635"), 5);
        _marker.Show(footing, channeling ? 1.28f + .13f * Mathf.Sin(time * 13) : counter ? 1.32f : guard ? 1.15f : .94f * scale, tint, 3);
        _wheel.Hide();
        if (cast == null || counter || guard || cast.Released && !(unit.Skills.HighAir || cast.Move.Id == "thunder")) return;
        var wheel = cast.Wheel;
        int mode = wheel.Shape.Mode switch { "line_skillshot" => 1, "cone_sector" => 2, "self_instant" => 3, _ => 0 };
        float radius = wheel.Shape.Mode == "auto_lock_range" ? (float)wheel.Range / 1000 : mode == 3 ? 1.3f :
            (float)(wheel.Shape.Radius * unit.Build.Stages.AimScaleAgainst(rival.Build.Stages));
        if (wheel.Shape.Mode == "self_ring") radius = Mathf.Min(radius, (float)wheel.Range / 1000);
        _wheel.Show(new(wheel.Center.X * .001f, 0, wheel.Center.Z * .001f), radius, _color, mode,
            (float)world.ClearRange(wheel) / 1000, -Mathf.Atan2((float)wheel.Z, (float)wheel.X), Mathf.Min(1, (float)cast.Elapsed / cast.ChargeTicks));
    }

    internal sealed class Decal
    {
        private readonly MeshInstance3D _plane;
        private readonly ShaderMaterial _shader = new() { Shader = GD.Load<Shader>("res://Shaders/cast_wheel.gdshader") };
        public Decal(Node3D root)
        {
            _plane = new()
            {
                Mesh = new PlaneMesh { Size = Vector2.One },
                MaterialOverride = _shader,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false
            };
            root.AddChild(_plane);
        }
        public void Hide() => _plane.Visible = false;
        public void Show(Vector3 at, float radius, Color color, int mode, float range = 0, float angle = 0, float progress = 1)
        {
            _plane.Visible = true;
            float extent = 2 * Mathf.Max(radius, range) + .025f;
            _plane.Position = new(at.X, .17f + at.Y, at.Z);
            _plane.Rotation = new(0, angle, 0);
            _plane.Scale = new(extent, 1, extent);
            _shader.SetShaderParameter("extent", extent);
            _shader.SetShaderParameter("mode", mode);
            _shader.SetShaderParameter("tint", color);
            _shader.SetShaderParameter("radius", radius);
            _shader.SetShaderParameter("length_m", range);
            _shader.SetShaderParameter("progress", progress);
        }
    }
}
