using System.IO;
using PokeFight.Core.Data;
using Godot;
using System;
using System.Collections.Generic;
using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Skills;

namespace PokeFight.Client;

// Opt-in smoke run. Inject the same keyboard events as interactive play.
internal sealed class ArenaCheck
{
    private readonly Main _game;
    private bool _blink, _beam, _wave, _orb, _jump, _sprint, _roll;
    private readonly bool _capture = Array.Exists(OS.GetCmdlineUserArgs(), s => s == "--capture");
    private int _frames;
    private ulong _last;
    private ulong _start;
    private readonly List<double> _times = [];
    public ArenaCheck(Main game, DataRegistry data)
    {
        _game = game;
        CheckAssets(data);
        void Press(Key key) => game._Input(new InputEventKey { Keycode = key, Pressed = true });
        void SelectTeam(int count)
        {
            if (game.Mode != count) Press(Key.Tab);
            for (int i = 0; i < count; i++) Press((Key)((int)Key.Key1 + i));
            Press(Key.Enter);
            if (game.Preview || game.World.Teams[0].Members.Count != count)
                throw new InvalidOperationException($"Select {count}");
        }
        foreach (int count in new[] { 3, 6 })
        {
            SelectTeam(count);
            var ai = new RivalBrain();
            int replacements = 0;
            for (int i = 0; i < 18000 && !game.Finished; i++)
            {
                game.World.Step([default, ai.Decide(game.World)]);
                if (game.World.Phase == BattlePhase.SwitchReady && game.World.PauseTicks == BattleWorld.ReadyTicks)
                    replacements++;
            }
            if (!game.Finished || game.World.Winner != 1 || replacements != count - 1)
                throw new InvalidOperationException($"AI did not finish {count} members");
            Press(Key.Enter);
            if (!game.Preview || game.World.Tick != 0) throw new InvalidOperationException("Rematch failed");
            GD.Print($"REMATCH PASS · {count} members, {replacements} replacements");
        }
        SelectTeam(3);
    }

    private static void CheckAssets(DataRegistry data)
    {
        var folder = Directory.CreateTempSubdirectory("pokefight-art-");
        string manifest = Path.Combine(folder.FullName, "asset_manifest.json");
        string sheet = Path.Combine(folder.FullName, "strip.png");
        try
        {
            using var img = Image.CreateEmpty(8, 4, false, Image.Format.Rgba8);
            img.Fill(Colors.Blue);
            img.FillRect(new(4, 0, 4, 4), Colors.Orange);
            if (img.SavePng(sheet) != Error.Ok) throw new IOException("Test texture");
            File.WriteAllText(manifest, """
                {"sprites":{
                  "absolmega/front/idle":{"files":["strip.png"]},
                  "absol/front/idle":{"files":["strip.png"],"columns":2,"fps":12},
                  "absolmega:shiny/back/cast":{"files":["strip.png","strip.png"],"fps":9},
                  "arcanine/front/idle":{"files":["strip.png"]},
                  "missing/front/idle":{"files":["missing.png"]}
                }}
                """);
            var pack = new AssetManifest(folder.FullName, data);
            var baseClip = pack.GetSpriteFrames("absol", "absolmega", false, false, AnimState.Move);
            var form = pack.GetSpriteFrames("absol", "absolmega", true, true, AnimState.Cast);
            var evolved = pack.BattleSprite(data.Species["absolmega"], "absolmega", AnimState.Move);
            var missingForm = pack.BattleSprite(data.Species["absolmegaz"], "absolmegaz", AnimState.Move);
            if (!evolved.External || evolved.Frames.Length != 1 || evolved.Frames[0].GetWidth() != 8 ||
                !missingForm.External || missingForm.Frames.Length != 2)
                throw new InvalidOperationException("Mega silhouette or fallback failed");
            var still = pack.GetSpriteFrames("arcanine", "", false, false, AnimState.Idle);
            var fallback = pack.GetSpriteFrames("missing", "", false, false, AnimState.Idle);
            if (!baseClip.External || baseClip.Frames.Length != 2 || baseClip.Frames[0].GetWidth() != 4 ||
                baseClip.Fps != 12 || form.Fps != 9 || form.Frames.Length != 2 || !still.External ||
                still.Frames.Length != 1 || fallback.External ||
                !ReferenceEquals(form, pack.GetSpriteFrames("absol", "absolmega", true, true, AnimState.Cast)))
                throw new InvalidOperationException("AssetManifest fallback or frame slicing failed");
            GD.Print("ASSETS PASS · sheet, sequence, form, static, missing, cache");
        }
        finally
        {
            File.Delete(manifest);
            File.Delete(sheet);
            folder.Delete();
        }
    }
    public void BeforeTick()
    {
        void Send(Key key, bool pressed = true) => _game._Input(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = pressed });
        void Tap(Key key) { Send(key); Send(key, false); }
        switch (_game.World.Tick)
        {
            case 1: Send(Key.D); Send(Key.Shift); break;
            case 5: Send(Key.D, false); Send(Key.Shift, false); Tap(Key.Space); break;
            case 42: Tap(Key.Alt); break;
            case 80: Tap(Key.Q); break;
            case 166: Tap(Key.E); break;
            case 230: Send(Key.R); break;
            case 279: Send(Key.R, false); break;
            case 306: Tap(Key.F); break;
            case 352: Tap(Key.N); break;
        }
    }
    public void AfterTick()
    {
        var unit = _game.World.Units[0];
        _jump |= unit.IsJumping;
        _sprint |= unit.IsSprinting;
        _roll |= unit.IsDodging;
        foreach (var e in _game.World.Events)
        {
            if (e.Slot != 0) continue;
            _blink |= e.Action == "blink";
            _orb |= e.Action == "launch";
            _beam |= e.Action == "apply_damage";
            _wave |= e.Action == "spawn_hitbox";
        }
        if (_game.World.Tick == 510)
        {
            bool ok = _blink && _beam && _wave && _orb && _jump && _sprint && _roll && _game.Field.Night;

            if (_times.Count > 0 && DisplayServer.GetName() != "headless")
            {
                _times.Sort();
                GD.Print($"Rendered {_times.Count} frames · {_times.Count * 1000000d / (Time.GetTicksUsec() - _start):F1} FPS · p95 {_times[(int)(_times.Count * .95)] * 1000:F2} ms");
            }
            _game._Input(new InputEventKey { Keycode = Key.Escape, Pressed = true });
            if (!_game.Frozen) ok = false;
            _game._Input(new InputEventKey { Keycode = Key.Enter, Pressed = true });
            if (_game.Frozen || _game.World.Tick != 0 || !_game.Preview) ok = false;
            GD.Print($"ARENA {(ok ? "PASS" : "FAIL")} counter={_blink} beam={_beam} quake={_wave} orb={_orb} jump={_jump} sprint={_sprint} dodge={_roll}");
            _game.GetTree().Quit(ok ? 0 : 1);
        }
    }
    public void Rendered()
    {
        if (_game.World.Tick < 65 && !_capture) return;
        ulong now = Time.GetTicksUsec();
        if (_frames++ == 0) _start = now;
        else _times.Add((now - _last) / 1000000d);
        _last = now;
        if (!_capture || DisplayServer.GetName() == "headless") return;
        if (_game.World.Tick is 15 or 75 or 143 or 158 or 268 or 347 or 505)
        {
            using var frame = _game.GetViewport().GetTexture().GetImage();
            frame.SavePng($"user://arena-{_game.World.Tick}.png");
        }
    }
}
