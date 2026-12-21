using Godot;
using System;
using System.Linq;
using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Switching;

namespace PokeFight.Client;

// Opt-in rehearsal using the same input and simulation steps as the local match.
internal sealed class TeamCheck(Main game)
{
    private int _frame, _faints, _ready;
    private bool _manual, _pivot, _rocks, _captured;
    private readonly bool _capture = OS.GetCmdlineUserArgs().Contains("--capture") && DisplayServer.GetName() != "headless";
    private void Tap(Key code, bool ctrl = false)
    {
        foreach (bool down in new[] { true, false })
            game._Input(new InputEventKey { Keycode = code, Pressed = down, CtrlPressed = ctrl });
    }
    private void Click(Vector2 point) => game._Input(new InputEventMouseButton
    { Position = point, ButtonIndex = MouseButton.Left, Pressed = true });
    private void Capture(string name)
    {
        if (!_capture) return;
        using var image = game.GetViewport().GetTexture().GetImage();
        Require(image.SavePng($"user://team-{name}.png") == Error.Ok, "capture");
    }
    private static void Require(bool value, string label)
    {
        if (!value) throw new InvalidOperationException(label);
    }
    public void Step(double delta)
    {
        try { Run(delta); }
        catch (Exception e)
        {
            GD.PushError($"TEAM FAIL at {_frame}: {e}");
            game.GetTree().Quit(1);
        }
    }
    private void Run(double delta)
    {
        switch (++_frame)
        {
            case 1:
                Tap(Key.Tab);
                foreach (var key in new[] { Key.Key6, Key.Key2, Key.Key3, Key.Key4, Key.Key5, Key.Key1 }) Tap(key);
                break;
            case 8:
                int remaining = game.World.PauseTicks;
                Click(BattleHud.Loadout.GetCenter());
                Require(game.ClimateTeam && game.World.PauseTicks == remaining, "loadout timer");
                Tap(Key.T);
                Require(!game.ClimateTeam && game.World.Teams[0].Order.SequenceEqual(new[] { 5, 1, 2, 3, 4, 0 }), "loadout order");
                break;
            case 15:
                Capture("preview");
                Click(BattleHud.Confirm.GetCenter());
                Require(game.World.TeamSize == 6 && game.World.Units[0].Build.Species.Id == "charizard", "six and lead");
                break;
            case 30: Capture("six"); Click(new(81, 527)); break;
            case 76:
                Require(game.World.Units[0].Build.Species.Id == "absol", "fifth bench slot");
                Tap(Key.Escape); Tap(Key.Enter);
                Click(BattleHud.Three.GetCenter());
                Click(new(160, 465)); Tap(Key.Key5); Tap(Key.Backspace); Tap(Key.Key4); Tap(Key.Key2);
                break;
            case 90: Capture("three"); Tap(Key.Enter); Require(game.World.TeamSize == 3 && !game.Preview, "three"); break;
            case 96: Tap(Key.F1); break;
            case 127: Capture("deploy"); break;
            case 143:
                _manual = game.World.Units[0].Build.Species.Id == "galvantula" && game.World.Teams[0].Cooldown > 0;
                Tap(Key.F2, true); break;
            case 148: Tap(Key.Q); break;
            case 183:
                _pivot = game.World.Units[0].Build.Species.Id == "scizor" && game.World.Teams[0].Cooldown > 0;
                Tap(Key.R); break;
            case 222:
                _rocks = game.World.Teams[1].Hazards.Rocks;
                Capture("rocks"); break;
        }
        var world = game.World;
        if (game.Finished)
        {
            if (!_captured) { _captured = true; return; }
            Capture("finish");
            Require(world.Winner == 1 && _manual && _pivot && _rocks && _faints == 2 && _ready == 2,
                $"winner={world.Winner} manual={_manual} pivot={_pivot} rocks={_rocks} faints={_faints} ready={_ready}");
            Tap(Key.Enter);
            Require(game.Preview && game.World.Tick == 0, "rematch");
            GD.Print($"TEAM PASS · six, three, manual, pivot, rocks, two replacements, result, rematch · {world.ActiveTicks} active ticks");
            game.GetTree().Quit();
            return;
        }
        Require(_frame < 1000, "match timeout");
        int steps = _frame > 230 ? 36 : 1;
        for (int i = 0; i < steps && !game.Finished; i++)
        {
            if (game.Choosing && world.PauseTicks == BattleWorld.FaintTicks)
            {
                _faints++;
                Tap(world.Teams[0].Available(2) ? Key.F2 : Key.F1);
            }
            if (game.Choosing && world.PauseTicks == 102) Capture("faint");
            if (world.Phase == BattlePhase.SwitchReady && world.PauseTicks == BattleWorld.ReadyTicks) _ready++;
            game.AdvanceBattle(delta);
        }
    }
}
