using System;
using System.Linq;
using Godot;
using PokeFight.Core.Combat;
using PokeFight.Core.Formulas;

namespace PokeFight.Client;

internal sealed class GimmickCheck(Main game)
{
    private int _frame;
    private bool _hit;
    private void Tap(Key key)
    {
        foreach (bool pressed in new[] { true, false }) game._Input(new InputEventKey { Keycode = key, Pressed = pressed });
    }
    private void Click(Vector2 p, MouseButton button = MouseButton.Left) => game._Input(new InputEventMouseButton { Position = p, ButtonIndex = button, Pressed = true });
    private void Require(bool ok, string step)
    {
        if (!ok) throw new InvalidOperationException($"frame {_frame} / {step}");
    }
    private void Capture(string name)
    {
        if (DisplayServer.GetName() == "headless" || !OS.GetCmdlineUserArgs().Contains("--capture")) return;
        using var image = game.GetViewport().GetTexture().GetImage();
        Require(image.SavePng($"user://gimmick-{name}.png") == Error.Ok, "capture");
    }
    public void Step(double delta)
    {
        try { Run(delta); }
        catch (Exception ex) { GD.PushError($"GIMMICK FAIL {ex}"); game.GetTree().Quit(1); }
    }
    private void Run(double delta)
    {
        var w = game.World;
        var view = game.Fighters[0];
        switch (++_frame)
        {
            case 4:
                Tap(Key.Key6); Tap(Key.Key2); Tap(Key.Key1);
                Click(new(1080, 452), MouseButton.Right); break;
            case 9:
                Capture("stones");
                int stone = Array.FindIndex(game.Options, x => x.Id == "charizarditey");
                Require(stone >= 0, "compatible stone");
                Click(BattleHud.Option(stone).GetCenter());
                Click(new(321, 450), MouseButton.WheelDown);
                Click(new(321, 450), MouseButton.Middle); break;
            case 14:
                Capture("preview"); Tap(Key.Enter);
                Require(w.Units[0].Build.Item == "charizarditey" && w.Teams[0].Members[1].PlannedTera == "Dark", "setup");
                Tap(Key.G); break;
            case 44:
                Require(w.Weather == Weather.Sun && view.SpriteId == "charizardmegay" && view.Transformation.Column, "mega and sun");
                Capture("mega"); GD.Print($"Gimmick sprite {view.SpriteId} external={view.External}"); break;
            case 94:
                Require(!view.Transformation.Column, "column ended"); Capture("sun"); Tap(Key.F1); break;
            case 141:
                Require(w.Units[0].Build.Species.Id == "scizor" && w.Teams[0].Members[1].IsMega, "reserve");
                Click(BattleHud.TeraButton.GetCenter()); break;
            case 166:
                Require(view.Transformation.Crown && w.Units[0].Build.TeraType == "Dark", "tera and crown");
                Capture("tera"); Tap(Key.F); break;
            case 191: Capture("blast"); break;
            case 219:
                Require(_hit && view.Transformation.Crown && !view.Transformation.Column, "tera blast");
                Capture("crown"); Tap(Key.Escape); Tap(Key.Enter); break;
            case 222:
                Require(game.Preview && !view.Transformation.Crown && w.Gimmicks.Used(0) == Gimmick.None, "rematch");
                GD.Print("GIMMICK PASS · preview, Mega Y, sun, switch, tera, crown, blast, restart"); game.GetTree().Quit(); return;
        }
        game.AdvanceBattle(delta);
        _hit |= game.World.Events.Any(e => e is { Action: "hit", MoveId: "terablast", Slot: 0 });
    }
}
