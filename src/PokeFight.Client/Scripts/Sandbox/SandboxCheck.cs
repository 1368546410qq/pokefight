using System;
using System.IO;
using System.Linq;
using Godot;
using PokeFight.Core.Formulas;

namespace PokeFight.Client;

public partial class Main
{
    private int? _labCheck;
    private string? _labShot;
    private void CaptureSandbox()
    {
        if (_labShot == null) return;
        if (OS.GetCmdlineUserArgs().Contains("--capture") && DisplayServer.GetName() != "headless")
        {
            using var image = GetViewport().GetTexture().GetImage();
            if (image.SavePng($"user://lab-{_labShot}.png") != Error.Ok) GetTree().Quit(1);
        }
        _labShot = null;
    }

    private void SandboxTest(double delta)
    {
        void Tap(Key key)
        {
            _Input(new InputEventKey { Keycode = key, Pressed = true });
            _Input(new InputEventKey { Keycode = key });
        }
        void Click(LabAction action) => _Input(new InputEventMouseButton
        {
            Position = BattleHud.LabButton(action).GetCenter(), Pressed = true, ButtonIndex = MouseButton.Left
        });
        void Check(bool ok, string step)
        {
            if (!ok) throw new InvalidOperationException($"frame {_labCheck}: {step}");
        }
        void Choose(LabAction action, string text, int count)
        {
            Click(action);
            var search = _page!.GetChildren().OfType<LineEdit>().Single();
            var list = _page.GetChildren().OfType<ItemList>().Single();
            Check(list.ItemCount == count, "catalog size");
            search.EmitSignal(LineEdit.SignalName.TextChanged, text);
            Check(list.ItemCount > 0 && list.GetItemMetadata(0).AsString() == text, "filter");
            search.EmitSignal(LineEdit.SignalName.TextSubmitted, text);
            Check(_page == null, "apply");
        }
        try
        {
            switch (_labCheck)
            {
                case 0:
                    Tap(Key.Key1);
                    Tap(Key.F6);
                    Check(Lab != null && !Online && !Preview, "entry");
                    Choose(LabAction.Player, "charizardmegax", _data.Species.Count);
                    Choose(LabAction.Target, "blastoise", _data.Species.Count);
                    Choose(LabAction.Response, "thunderbolt", _data.Moves.Count);
                    Choose(LabAction.Q, "flamethrower", _data.Moves.Count);
                    Check(World.Units[0].Build.Species.Id == "charizardmegax" && World.Units[1].Build.Species.Id == "blastoise", "forms");
                    GD.Print($"SANDBOX · flamethrower {Lab!.Data.Moves["flamethrower"].ChargeTimeSec:G}s · custom={Lab.Data.CustomMoves.Contains("flamethrower")}");
                    Tap(Key.P);
                    Tap(Key.Q);
                    Tap(Key.Period);
                    break;
                case 3:
                    Check(World.ActiveTicks == 1 && World.Units[0].Skills.Cast?.Move.Id == "flamethrower", "single step");
                    Tap(Key.P); break;
                case 65: Click(LabAction.E); break;
                case 70: _labShot = "picker"; break;
                case 74: Tap(Key.Escape); break;
                case 85:
                    Check(Lab!.Damage > 0 && World.Units[0].Skills.Cooldown(0) == 0, "free cooldown");
                    Tap(Key.C); Tap(Key.Q); break;
                case 145:
                    Check(World.Units[0].Skills.Cooldown(0) > 0, "real cooldown");
                    Tap(Key.C);
                    Check(World.Units[0].Skills.Cooldown(0) == 0, "cooldown clear");
                    Tap(Key.F5);
                    Check(Lab!.Notice.StartsWith("重载成功") && World.ActiveTicks == 0, "reload");
                    var valid = World;
                    ReloadLab(Path.Combine(_labRoot, "data", "generated"));
                    Check(World == valid && Lab.Notice.StartsWith("重载失败"), "keep good snapshot");
                    Choose(LabAction.Q, "thunder", _data.Moves.Count);
                    for (int i = 0; i < Skies.Length + 2; i++) Click(LabAction.Weather);
                    for (int i = 0; i < Grounds.Length + 1; i++) Click(LabAction.Terrain);
                    Check(World.Weather == Weather.Rain && World.Terrain == Terrain.Electric, "climate");
                    break;
                case 200: Tap(Key.Q); break;
                case 221:
                    Check(World.Units[0].Skills.Cast?.Wheel.Shape.AutoLock == true, "rain targeting");
                    _labShot = "cast"; break;
                case 290:
                    Check(Lab!.Damage > 0 && Lab.Events.Any(e => e.Message.Contains("HP")), "hit log");
                    _labShot = "hit"; break;
                case 298:
                    Tap(Key.Enter);
                    Tap(Key.R); Tap(Key.G); break;
                case 360:
                    Check(Lab!.Events.Any(e => e.Message == "blink"), "counter");
                    Tap(Key.Escape);
                    Check(Preview && Lab == null && World.Weather == Weather.Clear && _page == null && World.Teams[0].Order.SequenceEqual([0]), "exit");
                    GD.Print($"SANDBOX PASS · {_data.Species.Count} forms · {_data.Moves.Count} moves · {_data.CustomMoves.Count} custom");
                    GetTree().Quit(); return;
            }
            SandboxTick(delta);
            _labCheck++;
        }
        catch (Exception e) { GD.PushError($"SANDBOX FAIL {e}"); GetTree().Quit(1); }
    }
}
