using Godot;
using System;
using System.Collections.Generic;
using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Skills;

namespace PokeFight.Client;

internal sealed class Controls
{
    private static readonly Key[] Keys = [Key.Q, Key.E, Key.R, Key.F, Key.Key1, Key.Key2, Key.Key3, Key.Key4];
    private static readonly JoyButton[] Buttons = [JoyButton.X, JoyButton.Y, JoyButton.LeftShoulder, JoyButton.LeftStick];
    private readonly HashSet<Key> _down = [];
    private int? _pressed;
    private int _active;
    private bool _jump, _dodge, _right;
    private Vector2? _mouse;
    public void ClearActions() { _pressed = null; _jump = _dodge = false; }
    public void Receive(InputEvent ev)
    {
        if (ev is InputEventMouseMotion motion) _mouse = motion.Position;
        if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Right } click)
        {
            _right = click.Pressed;
            _dodge |= _right;
        }
        if (ev is InputEventKey { Echo: false } key)
        {
            Key code = key.PhysicalKeycode == Key.None ? key.Keycode : key.PhysicalKeycode;
            if (!key.Pressed) { _down.Remove(code); return; }
            _down.Add(code);
            int index = Array.IndexOf(Keys, code);
            if (index >= 0) _pressed = index % 4;
            _jump |= code == Key.Space;
            _dodge |= code == Key.Alt;
        }
        if (ev is InputEventJoypadButton { Pressed: true } button)
        {
            int i = Array.IndexOf(Buttons, button.ButtonIndex);
            if (i >= 0) _pressed = i;
            _jump |= button.ButtonIndex == JoyButton.A;
            _dodge |= button.ButtonIndex == JoyButton.B;
        }
    }
    public FrameInput Read(Camera3D camera, PokemonEntity hero, PokemonEntity opponent)
    {
        int Axis(Key pos, Key neg) => (_down.Contains(pos) ? 1 : 0) - (_down.Contains(neg) ? 1 : 0);
        Vector2 movement = new(Axis(Key.D, Key.A), Axis(Key.S, Key.W));
        bool pad = Input.GetConnectedJoypads().Count > 0;
        bool Held(JoyButton button) => pad && Input.IsJoyButtonPressed(0, button);
        var goal = Main.Point(opponent);
        if (_mouse is { } mouse)
        {
            // Rendering jitter must not change the aim sent to the simulation.
            float horizontal = camera.HOffset, vertical = camera.VOffset;
            camera.HOffset = camera.VOffset = 0;
            var origin = camera.ProjectRayOrigin(mouse);
            var ray = camera.ProjectRayNormal(mouse);
            camera.HOffset = horizontal;
            camera.VOffset = vertical;
            if (ray.Y < -.001f) goal = origin - ray * (origin.Y / ray.Y);
        }
        if (pad)
        {
            Vector2 stick = new(Input.GetJoyAxis(0, JoyAxis.LeftX), Input.GetJoyAxis(0, JoyAxis.LeftY));
            if (stick.Length() > .18f) movement = stick;
            Vector2 aim = new(Input.GetJoyAxis(0, JoyAxis.RightX), Input.GetJoyAxis(0, JoyAxis.RightY));
            if (aim.Length() > .18f) goal = Main.Point(hero) + new Vector3(aim.X, 0, aim.Y) * 13;
        }
        if (_pressed is int index) _active = index;
        var input = new FrameInput((int)(movement.X * 1000), (int)(movement.Y * 1000), _down.Contains(Key.Shift) || Held(JoyButton.RightShoulder),
            _jump || _down.Contains(Key.Space) || Held(JoyButton.A), _dodge || _right || _down.Contains(Key.Alt) || Held(JoyButton.B),
            _pressed, new((int)(goal.X * 1000), (int)(goal.Z * 1000)),
            _down.Contains(Keys[_active]) || _down.Contains(Keys[_active + 4]) || Held(Buttons[_active]));
        _jump = _dodge = false;
        _pressed = null;
        return input;
    }
}

internal sealed class RivalBrain
{
    private long _next = 105;
    private int _attack;
    public FrameInput Decide(BattleWorld world)
    {
        var hero = world.Units[0];
        var ai = world.Units[1];
        var team = world.Teams[1];
        int bench = 0;
        for (int i = 1; i < team.Members.Count; i++) if (team.Available(i) && (bench == 0 || team.Members[i].Hp > team.Members[bench].Hp)) bench = i;
        if (world.Phase != BattlePhase.Active || ai.Skills.PivotTicks > 0) return new(SwitchTo: bench);
        if (ai.Hp * 4 < ai.MaxHp && bench > 0 && team.Members[bench].Hp > ai.Hp * 2 && world.CanRecall(1) && ai.Skills.Cast == null)
            return new(SwitchTo: bench);
        var delta = Main.Point(hero) - Main.Point(ai);
        var dir = delta.Normalized();
        int? skill = null;
        if (world.ActiveTicks >= _next && ai.Skills.Cast == null)
        {
            int choice = (_attack++ % 6) switch { 0 => 0, 1 => 1, 2 => 2, 3 => 0, 4 => 3, _ => 1 };
            if (ai.Skills.Cooldown(choice) == 0) skill = choice;
            _next = world.ActiveTicks + (choice == 3 ? 150 : 112);
        }
        var move = dir * Mathf.Clamp((delta.Length() - 5.9f) * .7f, -.8f, 1) +
            new Vector3(-dir.Z, 0, dir.X) * (.37f * Mathf.Sin(world.ActiveTicks * .039f));
        return new((int)(move.X * 1000), (int)(move.Z * 1000), Skill: skill, Aim: new(hero.Position.X, hero.Position.Z));
    }
}
