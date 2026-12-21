using System;
using Godot;
using PokeFight.Core.Formulas;

namespace PokeFight.Client;

// Run at --fixed-fps 60. Use real casts for rain/Thunder, then isolate each rendering transition.
internal sealed class EnvironmentCheck
{
    private readonly Main _game;
    private int _frames;
    private bool _locked;
    private float _pausedRain;
    private readonly bool _capture = Array.Exists(OS.GetCmdlineUserArgs(), x => x == "--capture") && DisplayServer.GetName() != "headless";
    private void Tap(Key key)
    {
        foreach (var down in new[] { true, false }) _game._Input(new InputEventKey { Keycode = key, Pressed = down });
    }
    public EnvironmentCheck(Main game)
    {
        _game = game;
        foreach (var key in new[] { Key.T, Key.Key4, Key.Key1, Key.Key2, Key.Enter }) Tap(key);
    }
    private void Require(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException($"frame {_frames}: {label}");
    }
    private void Sample(Weather kind)
    {
        float value = _game.Field.Climate.Weight(kind);
        Require(value > .99f, $"{kind} weight {value}");
        if (_capture)
        {
            using var img = _game.GetViewport().GetTexture().GetImage();
            Require(img.SavePng($"user://weather-{kind}.png") == Error.Ok, "capture");
        }
        GD.Print($"WEATHER {kind} · {value:F2}");
    }
    public void Rendered()
    {
        try
        {
            var w = _game.World;
            var view = _game.Field.Climate;
            if (w.Units[0].Skills.Cast is { Move.Id: "thunder", Wheel.Shape.AutoLock: true }) _locked = true;
            switch (++_frames)
            {
                case 3: Tap(Key.Q); break;
                case 55: Tap(Key.E); break;
                case 72: Require(view.Weight(Weather.Rain) is > .3f and < .7f, $"fade in / {w.Weather} {view.Weight(Weather.Rain)} tick {w.ActiveTicks} move {w.Units[0].Skills.Moves[0].Id}"); break;
                case 135:
                    Require(_locked && w.Units[1].Hp < w.Units[1].MaxHp, "rain thunder");
                    Sample(Weather.Rain); w.Weather = Weather.Snow; w.Terrain = Terrain.Psychic; break;
                case 180:
                    Require(view.Weight(Weather.Rain) is > .4f and < .6f && view.Weight(Weather.Snow) is > .4f and < .6f, "crossfade"); break;
                case 235: Require(view.Wetness is > .5f and < 1, "lingering puddles"); Sample(Weather.Snow); w.Weather = Weather.Sandstorm; w.Terrain = Terrain.Electric; break;
                case 335: Sample(Weather.Sandstorm); w.Weather = Weather.Sun; w.Terrain = Terrain.Grassy; break;
                case 435: Sample(Weather.Sun); w.Weather = Weather.StrongWinds; w.Terrain = Terrain.Misty; break;
                case 535: Require(view.Wetness == 0, "dry after sun"); Sample(Weather.StrongWinds); w.Weather = Weather.Clear; w.Terrain = Terrain.None; Tap(Key.F1); break;
                case 585: Tap(Key.Q); break;
                case 635:
                    Sample(Weather.Clear);
                    w.Weather = Weather.Rain;
                    break;
                case 665:
                    _pausedRain = view.Weight(Weather.Rain);
                    Require(_pausedRain is > .2f and < .3f, "partial rain");
                    w.Weather = Weather.Clear;
                    Tap(Key.Escape);
                    break;
                case 675:
                    Require(_game.Frozen && Mathf.IsEqualApprox(view.Weight(Weather.Rain), _pausedRain), "pause during fade");
                    Tap(Key.Escape);
                    break;
                case 720:
                    Require(Mathf.Abs(view.Weight(Weather.Rain) - _pausedRain * .5f) < .02f, "retarget from partial rain");
                    break;
                case 775:
                    Require(view.Weight(Weather.Clear) > .99f, "return to clear");
                    Require(w.TrickRoomTicks > 0, "trick room cast");
                    if (_capture)
                    {
                        using var image = _game.GetViewport().GetTexture().GetImage();
                        Require(image.SavePng("user://weather-Room.png") == Error.Ok, "room");
                    }
                    GD.Print("ENVIRONMENT PASS · rain lock, 1.5s crossfade, five climates, clear, pause, retarget, trick room");
                    _game.GetTree().Quit(); break;
            }
        }
        catch (Exception e) { GD.PushError($"ENVIRONMENT FAIL {e}"); _game.GetTree().Quit(1); }
    }
}
