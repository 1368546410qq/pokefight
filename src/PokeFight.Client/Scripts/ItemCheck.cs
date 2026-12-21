using Godot;
using System;
using PokeFight.Core.Combat;
using PokeFight.Core.Formulas;

namespace PokeFight.Client;

// Drive actual UI events. Inject deterministic hits so the rehearsal does not depend on AI timing.
internal sealed class ItemCheck(Main game)
{
    private int _frame;
    private readonly bool _capture = DisplayServer.GetName() != "headless" && Array.Exists(OS.GetCmdlineUserArgs(), s => s == "--capture");
    private void Tap(Key code)
    {
        foreach (bool down in new[] { true, false }) game._Input(new InputEventKey { Keycode = code, Pressed = down });
    }
    private void Click(Vector2 point, MouseButton button = MouseButton.Left) =>
        game._Input(new InputEventMouseButton { Position = point, ButtonIndex = button, Pressed = true });
    private void Capture(string id)
    {
        if (!_capture) return;
        using var image = game.GetViewport().GetTexture().GetImage();
        Require(image.SavePng($"user://items-{id}.png") == Error.Ok, "capture");
    }
    private void Require(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException($"frame {_frame} / {label}");
    }
    public void Step(double delta)
    {
        try { Run(delta); }
        catch (Exception e) { GD.PushError($"ITEM FAIL {e}"); game.GetTree().Quit(1); }
    }
    private void Run(double delta)
    {
        var w = game.World;
        var team = w.Teams[0];
        var bag = team.Bag;
        switch (++_frame)
        {
            case 3:
                Tap(Key.Key1); Tap(Key.Key2); Tap(Key.Key3);
                Tap(Key.B); Require(!game.World.TrainerItemsEnabled, "pure mode"); Tap(Key.B);
                Click(new(150, 470), MouseButton.Right); break;
            case 9:
                Capture("held"); Click(BattleHud.Option(5).GetCenter());
                Require(team.Roster[0].Build.Item == "choiceband", "held picker");
                Tap(Key.X);
                game._Input(new InputEventMouseMotion { Position = BattleHud.Option(1).GetCenter() }); break;
            case 15:
                Capture("picker"); Click(BattleHud.Option((int)TrainerItem.FullRestore).GetCenter());
                Require(bag.Slots[1] == TrainerItem.FullRestore, "duplicate"); break;
            case 21:
                Capture("preview"); Tap(Key.Enter); Require(!game.Preview, "confirmed");
                w.Step([], [new(1, 0, "tackle", new(100, false))]);
                w.TryInflict(0, MajorStatus.Burn); Tap(Key.Z); break;
            case 27:
                Require(bag.Remaining > 0, "channel"); Tap(Key.Alt); break;
            case 29:
                Require(bag.Remaining == 0 && bag.Cooldown == 0 && bag.Slots[0] == TrainerItem.FullRestore, "cancel"); break;
            case 45: Click(new(1007, 654)); break;
            case 83: Capture("channel"); Tap(Key.Q); break;
            case 117:
                Require(bag.Cooldown == 900 && bag.Slots[0] == TrainerItem.None && w.Units[0].Build.Status == MajorStatus.None &&
                    w.Units[0].Hp == w.Units[0].MaxHp && w.Units[0].Skills.Cast == null, "restore");
                Tap(Key.X); Tap(Key.R); break;
            case 169:
                Require(w.Units[0].ChoiceSlot == 2 && bag.Slots[1] == TrainerItem.FullRestore, "lock");
                Capture("cooldown");
                Tap(Key.Escape); Tap(Key.Enter); Tap(Key.Key1); Tap(Key.Key2); Tap(Key.Key3); Tap(Key.Enter);
                var next = game.World;
                Require(next.Teams[0].Bag.Cooldown == 0 && next.Teams[0].Bag.Slots[0] == TrainerItem.FullRestore, "restock");
                for (int n = 0; n < 2; n++)
                {
                    next.Step([], [new(1, 0, "tackle", new(100, false, PowerOverride: 4000))]);
                    for (int i = 0; i < BattleWorld.FaintTicks + BattleWorld.ReadyTicks; i++) next.Step();
                }
                Tap(Key.C); Require(game.PendingRevive == 2, "choose reserve"); Tap(Key.F2);
                break;
            case 220: Capture("revive"); break;
            case 259:
                Require(team.Alive == 2 && team.Members[2].Hp == team.Members[2].MaxHp / 2 && bag.Cooldown == 1080, "revive");
                GD.Print("ITEM PASS · loadout, pure mode, dodge, restore, lock, cooldown, rematch, bench revival");
                game.GetTree().Quit(); return;
        }
        game.AdvanceBattle(delta);
    }
}
