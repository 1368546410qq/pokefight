using Godot;
using System;
using System.Linq;
using PokeFight.Core.Combat;

namespace PokeFight.Client;

internal sealed class DoublesCheck(Main game)
{
    private int _frame;
    private bool _jump, _hit, _enemyJump;
    private void Tap(Key key, bool shift = false)
    {
        foreach (bool down in new[] { true, false }) game._Input(new InputEventKey { Keycode = key, Pressed = down, ShiftPressed = shift });
    }
    private void Capture(string name)
    {
        if (DisplayServer.GetName() == "headless" || !OS.GetCmdlineUserArgs().Contains("--capture")) return;
        using var image = game.GetViewport().GetTexture().GetImage();
        Require(image.SavePng($"user://doubles-{name}.png") == Error.Ok, "capture");
    }
    private void Require(bool ok, string step)
    {
        if (!ok) throw new InvalidOperationException($"frame {_frame} / {step}");
    }
    public void Step(double delta)
    {
        try { Run(delta); } catch (Exception e) { GD.PushError($"DOUBLES FAIL {e}"); game.GetTree().Quit(1); }
    }
    private void Run(double delta)
    {
        var w = game.World;
        switch (++_frame)
        {
            case 4: Tap(Key.D); Tap(Key.Key1); Tap(Key.Key2); Tap(Key.Key3); Tap(Key.Key4); break;
            case 10: Capture("preview"); Tap(Key.Enter); Require(w.Doubles && w.Units.Count == 4, "selection"); Tap(Key.Key1, true); break;
            case 18: Require(w.Units[0].HelpingTicks > 0 && w.Units[0].Skills.Cast == null, "command"); Tap(Key.Q); break;
            case 37: Capture("help"); break;
            case 60: Capture("jump"); break;
            case 82:
                Require(_jump && (_hit || _enemyJump) && w.Units[2].Hp == w.Units[2].MaxHp && _hit == (w.Units[0].HelpingTicks == 0), $"earthquake jump={_jump} hit={_hit} hp={w.Units[2].Hp}/{w.Units[2].MaxHp} help={w.Units[0].HelpingTicks}");
                Tap(Key.Tab); Require(game.LocalSide == 2, "instant control"); Tap(Key.B); break;
            case 90: Require(w.Controlled(0) == 2 && w.Partner(0).Stance == PartnerStance.DefensiveDodge, "stance"); Capture("swap"); Tap(Key.Tab); Tap(Key.B); Tap(Key.Key2, true); break;
            case 158: Require(w.Side(0).WideGuard > 0 && w.Partner(0).Stance == PartnerStance.FocusLeaderTarget, "wide guard"); Capture("guard"); Tap(Key.F1); break;
            case 215:
                Require(w.Units[0].Build.Species.Id == "greninja", "reserve");
                Tap(Key.Escape); Tap(Key.Enter); Tap(Key.Tab); Require(game.Preview && game.Mode == 3, "reset");
                GD.Print("DOUBLES PASS · 6 pick 4, helping hand, jump, instant control, tactics, wide guard, reserve"); game.GetTree().Quit(); return;
        }
        game.AdvanceBattle(delta);
        if (!game.Preview) _enemyJump |= w.Units[1].IsJumping && w.Units[3].IsJumping;
        if (!game.Preview) { _jump |= w.Units[2].Position.Y > 0; _hit |= w.Events.Any(e => e is { Slot: 0, Action: "hit", MoveId: "earthquake" }); }
    }
}
