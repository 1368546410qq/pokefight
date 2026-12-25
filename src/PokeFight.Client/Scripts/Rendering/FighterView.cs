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
    private float _stride, _velX, _velZ, _lastY;
    private bool _wasAirborne;
    private float _skew, _bend, _squashX = 1f, _squashY = 1f, _tilt;
    private float _attackTimer, _attackDuration, _landSquash, _faintProgress;
    private string _attackKind = "";
    private Vector3 _attackDir = Vector3.Right;
    private float _hitSkewDir;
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
    private void ResetImpact()
    {
        Flash = Power = _hold = _kick = 0;
        _skew = _bend = _tilt = _attackTimer = _landSquash = _faintProgress = 0;
        _squashX = _squashY = 1f;
        _wasAirborne = false;
    }
    public void Light(Color tint, float amount)
    {
        _glow = tint;
        Power = Mathf.Max(Power, amount);
    }
    public void TriggerAction(string kind, Vector3 direction)
    {
        var flat = direction with { Y = 0 };
        _attackDir = flat.LengthSquared() > 0.001f ? flat.Normalized() : Vector3.Right;
        _attackKind = kind;
        _attackDuration = kind switch { "lunge" => 0.28f, "melee" => 0.30f, "ranged" => 0.24f, _ => 0.34f };
        _attackTimer = _attackDuration;
    }
    public void Impact(Vector3 point, Vector3 direction, float pause, float strength, bool reduced)
    {
        Flash = reduced ? .32f : 1;
        _hold = reduced ? 0 : pause;
        _anchor = point;
        _away = direction.Normalized() * Mathf.Min(.34f, .18f * strength) * (reduced ? .35f : 1);
        _hitSkewDir = direction.X >= 0 ? 1f : -1f;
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
        if (dt > 0.0001f)
        {
            _velX = Mathf.Lerp(_velX, (p.X - _previous.X) / dt, 0.35f);
            _velZ = Mathf.Lerp(_velZ, (p.Z - _previous.Z) / dt, 0.35f);
        }
        float speedFlat = Mathf.Sqrt(_velX * _velX + _velZ * _velZ);
        _stride = speedFlat > 0.25f || p.DistanceSquaredTo(_previous) > .00001f ? .08f : _stride - dt;
        bool moving = _stride > 0;
        bool airborne = unit.IsJumping || p.Y - world.GroundHeight(unit) * 0.001f > 0.22f;
        if (_wasAirborne && !airborne && unit.Hp > 0) _landSquash = 1f;
        _wasAirborne = airborne;
        float velY = dt > 0.0001f ? (p.Y - _lastY) / dt : 0f;
        _lastY = p.Y;
        _previous = p;
        var anim = Flash > .1f ? AnimState.Hit : cast != null ? AnimState.Cast : moving ? AnimState.Move : AnimState.Idle;
        var clip = _clips[(int)anim];
        var image = clip.Frames[(int)(time * clip.Fps) % clip.Frames.Length];
        if (image != _last)
        {
            _material.SetShaderParameter("sprite", image);
            _last = image;
        }
        // === Procedural paper-rig pose calculation (works for ALL 1,416 Pokémon) ===
        float targetSkew = 0f, targetBend = 0f, targetSqX = 1f, targetSqY = 1f, targetTilt = 0f;
        float hopBob = 0f;
        Vector3 actionOffset = Vector3.Zero;
        float facingSign = rival.Position.X >= unit.Position.X ? 1f : -1f;

        if (unit.Hp <= 0)
        {
            _faintProgress = Mathf.Min(1f, _faintProgress + dt * 3.8f);
            float ease = 1f - (1f - _faintProgress) * (1f - _faintProgress);
            targetTilt = -facingSign * 1.28f * ease;
            targetSqY = Mathf.Lerp(1f, 0.72f, ease);
            targetSqX = Mathf.Lerp(1f, 1.12f, ease);
        }
        else
        {
            _faintProgress = 0f;
            // Idle breathing + gentle sway
            float breath = Mathf.Sin(time * 3.4f + slot * 1.7f);
            targetSqY = 1f + breath * 0.042f;
            targetSqX = 1f - breath * 0.032f;
            targetTilt = Mathf.Sin(time * 1.7f + slot) * 0.035f;

            // Locomotion: hop-stride, waddle, sprint lean
            if (moving && !airborne)
            {
                float freq = unit.IsSprinting ? 17f : 12.5f;
                float cycle = time * freq + slot * 2.1f;
                float absWave = Mathf.Abs(Mathf.Sin(cycle));
                hopBob = absWave * (unit.IsSprinting ? 0.25f : 0.16f);
                targetTilt = Mathf.Sin(cycle) * (unit.IsSprinting ? 0.12f : 0.08f);
                float leanStrength = Mathf.Clamp(_velX * 0.042f, -0.24f, 0.24f);
                targetSkew += leanStrength;
                targetBend += leanStrength * 0.55f;
                targetSqY = 0.94f + absWave * 0.12f;
                targetSqX = 1.05f - absWave * 0.09f;
            }

            // Dodge dash lean
            if (unit.IsDodging || predictedDodge)
            {
                float dashDir = Mathf.Abs(_velX) > 0.1f ? Mathf.Sign(_velX) : facingSign;
                targetSkew = dashDir * 0.34f;
                targetBend = dashDir * 0.18f;
                targetSqX = 1.18f;
                targetSqY = 0.86f;
            }

            // Jump takeoff stretch & landing squash
            if (airborne)
            {
                float stretch = Mathf.Clamp(velY * 0.035f, -0.14f, 0.22f);
                targetSqY += stretch;
                targetSqX -= stretch * 0.65f;
                targetTilt += Mathf.Clamp(_velX * 0.025f, -0.14f, 0.14f);
            }
            if (_landSquash > 0f)
            {
                _landSquash = Mathf.Max(0f, _landSquash - dt * 5.2f);
                float s = _landSquash * _landSquash;
                targetSqY -= 0.22f * s;
                targetSqX += 0.22f * s;
            }

            // Cast charge pullback & tension tremor
            if (cast is { Released: false })
            {
                float tCharge = Mathf.Min(1f, cast.Elapsed / (float)Math.Max(1, cast.ChargeTicks));
                float aimSign = cast.Wheel.X >= 0 ? 1f : -1f;
                targetSqY -= 0.17f * tCharge;
                targetSqX += 0.16f * tCharge;
                targetSkew -= aimSign * 0.20f * tCharge;
                targetBend -= aimSign * 0.10f * tCharge;
                if (tCharge > 0.55f)
                {
                    float jitter = Mathf.Sin(time * 58f) * 0.035f * (tCharge - 0.55f) * 2.2f;
                    targetSkew += jitter;
                }
            }

            // Attack release spring animation (melee lunge / ranged recoil / status pulse)
            if (_attackTimer > 0f)
            {
                _attackTimer = Mathf.Max(0f, _attackTimer - dt);
                float u = 1f - _attackTimer / Math.Max(0.01f, _attackDuration);
                float snap = Mathf.Sin(Mathf.Min(1f, u * 1.4f) * Mathf.Pi);
                float dirSign = _attackDir.X >= 0 ? 1f : -1f;
                if (_attackKind is "melee" or "lunge")
                {
                    float lungeAmt = _attackKind == "lunge" ? 0.42f : 0.34f;
                    actionOffset = _attackDir * (snap * lungeAmt);
                    targetSkew += dirSign * 0.36f * snap;
                    targetBend += dirSign * 0.24f * snap;
                    targetSqX += 0.14f * snap;
                    targetSqY -= 0.08f * snap;
                }
                else if (_attackKind == "ranged")
                {
                    actionOffset = -_attackDir * (snap * 0.20f);
                    targetSkew -= dirSign * 0.24f * snap;
                    targetBend -= dirSign * 0.14f * snap;
                    targetSqX += 0.10f * snap;
                    targetSqY += 0.06f * snap;
                }
                else
                {
                    targetSqY += 0.22f * snap;
                    targetSqX -= 0.12f * snap;
                    hopBob += 0.14f * snap;
                }
            }

            // Hit knockback deformation
            if (_kick > 0f)
            {
                float k = _kick * _kick;
                targetSkew += _hitSkewDir * 0.32f * k;
                targetBend += _hitSkewDir * 0.22f * k;
                targetSqX += 0.16f * k;
                targetSqY -= 0.16f * k;
            }
        }

        float damp = 1f - Mathf.Exp(-18f * Math.Max(dt, 0.008f));
        _skew = Mathf.Lerp(_skew, targetSkew, damp);
        _bend = Mathf.Lerp(_bend, targetBend, damp);
        _squashX = Mathf.Lerp(_squashX, Mathf.Clamp(targetSqX, 0.65f, 1.45f), damp);
        _squashY = Mathf.Lerp(_squashY, Mathf.Clamp(targetSqY, 0.60f, 1.42f), damp);
        _tilt = Mathf.Lerp(_tilt, targetTilt, damp);

        float scale = unit.IsDynamaxed ? 2.6f : 1f;
        float progress = team.Remaining / (float)SwitchManager.TransitionTicks;
        float red = team.Phase switch { SwitchPhase.Recalling => 1 - progress, SwitchPhase.Deploying => progress, _ => 0 };
        float h = (unit.Hp <= 0 ? Mathf.Lerp(1.87f, 1.15f, _faintProgress) : 1.87f) * scale * (1 - .78f * red);
        _body.Scale = new(h * image.GetWidth() / image.GetHeight(), h, 1);
        _body.Position = p + actionOffset + new Vector3(0, h * .39f + .07f + hopBob, -h * .315f);
        _reflection.Visible = true;
        _reflection.Scale = new(_body.Scale.X, h * 1.22f, 1);
        _reflection.Position = p + actionOffset + Vector3.Up * (h * .61f + .07f + hopBob);

        _material.SetShaderParameter("skew_x", _skew);
        _material.SetShaderParameter("bend_x", _bend);
        _material.SetShaderParameter("squash", new Vector2(_squashX, _squashY));
        _material.SetShaderParameter("tilt_z", _tilt);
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
