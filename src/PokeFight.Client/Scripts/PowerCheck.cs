using Godot;
using System;
using System.Linq;
using PokeFight.Core.Combat;

namespace PokeFight.Client;

internal sealed class PowerCheck(Main game)
{
    private int _frame, _hp;
    private bool _released, _maxHit;
    private void Tap(Key key)
    {
        foreach (bool down in new[] { true, false }) game._Input(new InputEventKey { Keycode = key, Pressed = down });
    }
    private void Click(Vector2 point, MouseButton button = MouseButton.Left) => game._Input(new InputEventMouseButton { Position = point, ButtonIndex = button, Pressed = true });
    private void Require(bool ok, string step)
    {
        if (!ok) throw new InvalidOperationException($"frame {_frame} / {step}");
    }
    private void Capture(string name)
    {
        if (DisplayServer.GetName() == "headless" || !OS.GetCmdlineUserArgs().Contains("--capture")) return;
        using var image = game.GetViewport().GetTexture().GetImage();
        Require(image.SavePng($"user://power-{name}.png") == Error.Ok, "capture");
    }
    public void Step(double delta)
    {
        try { Run(delta); }
        catch (Exception ex) { GD.PushError($"POWER FAIL {ex}"); game.GetTree().Quit(1); }
    }
    private void Run(double delta)
    {
        var w = game.World;
        var view = game.Fighters[0];
        switch (++_frame)
        {
            case 4:
                Tap(Key.T); Tap(Key.Key6); Tap(Key.Key1); Tap(Key.Key2);
                Tap(Key.P); Tap(Key.Y);
                Click(new(1080, 460), MouseButton.Right); break;
            case 9:
                Capture("items");
                int crystal = Array.FindIndex(game.Options, x => x.Id == "firiumz");
                Require(crystal >= 0, "crystal"); Click(BattleHud.Option(crystal).GetCenter()); break;
            case 14:
                Capture("preview"); Tap(Key.Enter);
                Require(w.Gimmicks.Rules.MaxGimmicksPerPlayer == 4 && w.Units[0].Build.Gigantamax, "rules and factor");
                Tap(Key.J); break;
            case 21:
                Capture("armed"); Require(w.Units[0].Skills.Moves[3].Id == "infernooverdrive", "Z mapping"); Tap(Key.F); break;
            case 61:
                Require(_released && game.Field.Finisher > 0, "finisher"); Capture("z"); break;
            case 107:
                _hp = w.Units[0].MaxHp; Click(BattleHud.MaxButton.GetCenter()); break;
            case 137:
                Require(view.PowerView.Visible && view.SpriteId == "charizardgmax" && w.Units[0].MaxHp == _hp * 2 &&
                    w.Units[0].Skills.Moves[3].Id == "gmaxwildfire" && w.Units[0].Skills.Moves[0].Id == "maxguard", "G-Max");
                Capture("giant"); Tap(Key.F); break;
            case 191:
                Require(_maxHit && w.Units[0].Skills.Cooldown(0) > 0, "G-Max impact"); Capture("impact"); Tap(Key.F1); break;
            case 245:
                Require(!view.PowerView.Visible && w.Teams[0].Members[1].MaxHp == _hp && w.Teams[0].Members[1].Skills.Moves[3].Id == "flamethrower", "exit");
                Tap(Key.Escape); Tap(Key.Enter); Tap(Key.P); break;
            case 250:
                Require(game.Preview && game.World.Gimmicks.Rules.MaxGimmicksPerPlayer == 2 && !view.PowerView.Visible, "reset");
                GD.Print("POWER PASS · free battle, Z crystal, finisher, Gigantamax, Max Guard, shared cooldown, exit, reset"); game.GetTree().Quit(); return;
        }
        game.AdvanceBattle(delta);
        _released |= game.World.Events.Any(e => e is { Action: "z_release", Slot: 0 });
        _maxHit |= game.World.Events.Any(e => e is { Action: "hit", MoveId: "gmaxwildfire", Slot: 0 });
    }
}
