using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Formulas;

namespace PokeFight.Client;

// Use rendered frame timestamps rather than physics delta or Engine.GetFramesPerSecond().
internal sealed class VenueCheck(Main game)
{
    private readonly bool _benchmark = OS.GetCmdlineUserArgs().Contains("--benchmark");
    private readonly bool _rain = OS.GetCmdlineUserArgs().Contains("--rain");
    private readonly bool _capture = OS.GetCmdlineUserArgs().Contains("--capture") && DisplayServer.GetName() != "headless";
    private readonly List<ulong> _intervals = [];
    private ulong _last;
    private int _index, _frame;
    private bool _slow;
    private static readonly DayPhase[] Phases = [DayPhase.Night, DayPhase.Noon, DayPhase.Dusk, DayPhase.Dawn, DayPhase.Dusk, DayPhase.Noon];
    private void Tap(Key key) => game._Input(new InputEventKey { Keycode = key, Pressed = true });
    private void Capture(string name)
    {
        if (!_capture) return;
        using var image = game.GetViewport().GetTexture().GetImage();
        if (image.SavePng($"user://venue-{name}.png") != Error.Ok) throw new InvalidOperationException(name);
    }
    public void Step(double delta)
    {
        if (_frame == 0 && _benchmark && (DisplayServer.GetName() == "headless" || OS.GetCmdlineArgs().Contains("--fixed-fps")))
        {
            GD.PushError("Use a graphics window and real time for --benchmark"); game.GetTree().Quit(1); return;
        }
        if (_frame == 0)
        {
            game.ResetBattle(); Tap(Key.D);
            Tap(Key.Key1); Tap(Key.Key2); Tap(Key.Key3); Tap(Key.Key4);
            for (int i = 0; i < 6 && (int)game.Field.Map != _index; i++) Tap(Key.A);
            var time = _benchmark ? DayPhase.Cycle : Phases[_index];
            for (int i = 0; i < 5 && game.Field.Time != time; i++) Tap(Key.N);
            Tap(Key.Enter);
            if (game.Preview || game.World.Units.Count != 4 || game.Field.Time != time || (int)game.Field.Map != _index)
            {
                GD.PushError("VENUE FAIL · selection"); game.GetTree().Quit(1); return;
            }
            if (_rain) game.World.Weather = Weather.Rain;
            _frame++;
        }
        if (game.World.ActiveTicks == (_benchmark ? 100 : 21)) { Tap(Key.E); game._Input(new InputEventKey { Keycode = Key.E, Pressed = false }); }
        game.AdvanceBattle(delta);
    }
    public void Rendered()
    {
        if (_frame == 0) return;
        ulong now = Time.GetTicksUsec();
        // Give the rain transition its full 1.5 s even on machines rendering hundreds of frames/s.
        if (_benchmark && _frame > 60 && (!_rain || game.Field.Climate.Wetness >= .99f)) _intervals.Add(now - _last);
        _last = now;
        if (!_benchmark && _frame == 16) Capture(game.Field.Map.ToString());
        if (!_benchmark && _frame == 56) { Capture(game.Field.Map + "-cast"); game.World.Weather = Weather.Rain; }
        _frame++;
        if (_benchmark ? _intervals.Count < 240 : _frame <= 155) return;
        if ((_rain || !_benchmark) && game.Field.Climate.Wetness < .99f)
        {
            GD.PushError("VENUE FAIL · rain"); game.GetTree().Quit(1); return;
        }
        if (_benchmark)
        {
            _intervals.Sort();
            double fps = 1000000d / _intervals.Average(x => (double)x);
            double p95 = _intervals[_intervals.Count * 95 / 100] / 1000d;
            _slow |= fps < 60 || p95 > 1000d / 60;
            GD.Print($"VENUE {game.Field.Map} · {_intervals.Count} frames · {fps:F1} FPS · p95 {p95:F2} ms");
            _intervals.Clear();
        }
        else Capture(game.Field.Map + "-rain");
        _frame = 0;
        if (++_index != Phases.Length) return;
        bool ok = !_slow && (_benchmark || CheckCycle());
        GD.Print($"VENUE {(ok ? "PASS" : "FAIL")} · six arenas / doubles / rain={_rain}");
        game.GetTree().Quit(ok ? 0 : 1);
    }
    private bool CheckCycle()
    {
        game.ResetBattle(); Tap(Key.Tab); Tap(Key.Key1); Tap(Key.Key2); Tap(Key.Key3);
        for (int i = 0; i < 5 && game.Field.Time != DayPhase.Cycle; i++) Tap(Key.N);
        Tap(Key.Enter);
        if (game.Preview || game.Field.Time != DayPhase.Cycle) return false;
        foreach (var label in new[] { "黎明", "正午", "黄昏", "深夜", "黎明" })
        {
            game.Field.Update(Vector3.Zero, Vector3.Right, 0);
            if (game.Field.PhaseLabel != label) return false;
            for (int i = 0; i < 1800; i++) game.World.Step();
        }
        return true;
    }
}
