using System;
using System.IO;
using System.Linq;
using Godot;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Combat;
using PokeFight.Core.Net;
using PokeFight.Core.Formulas;
using File = System.IO.File;

namespace PokeFight.Client;

// Independent Godot processes. Only the room code and completion signals use the test directory.
public partial class Main
{
    private string? _testRole;
    private string _folder = "";
    private ulong _started, _completeAt;
    private int _stage;
    private bool _zReleased, _maxSeen, _maxSent, _transformed, _activated, _blink, _dodge, _predicted, _delayObserved, _walking;
    private int _motionStage;
    private float _largestStep;
    private float _settledError = float.PositiveInfinity;
    private Vector3? _prior, _priorEnemy;
    private bool _doubleTest, _fourTest, _helpSeen, _controlSeen, _ordered;
    private int _moveMask, _castMask;
    private int ExpectedSeat => _testRole switch { "host" => 0, "ally" => 2, "rival" => 3, _ => 1 };
    private bool _quick, _attacked, _switched, _hit, _passed, _usedBag;
    private string TestFile(string name) => Path.Combine(_folder, name);
    private void InitOnlineCheck(string[] args)
    {
        int pos = Array.IndexOf(args, "--online-test");
        _testRole = args[pos + 1]; _folder = args[pos + 2]; _address = args[pos + 3];
        if (Array.IndexOf(args, "--relay") is int relay && relay >= 0) _testPort = int.Parse(args[relay + 1]);
        _fourTest = args.Contains("--four"); _doubleTest = _fourTest || args.Contains("--doubles");
        _quick = args.Contains("--quick"); _started = Time.GetTicksMsec();
        Lobby();
    }
    private void FailCheck(string reason)
    {
        if (_passed) return;
        GD.PrintErr($"ONLINE FAIL {_testRole} stage={_stage} {reason}"); GetTree().Quit(1);
    }
    private void Snap(string name)
    {
        if (_testRole == "host" && OS.GetCmdlineUserArgs().Contains("--capture"))
            GetViewport().GetTexture().GetImage().SavePng(TestFile(name + ".png"));
    }
    private void ClickButton(string name) => _page!.GetChildren().OfType<Button>().First(b => b.Text == name).EmitSignal(BaseButton.SignalName.Pressed);
    private void Press(Key key, bool down = true) => _Input(new InputEventKey { Keycode = key, Pressed = down });
    private void OnlineCheck()
    {
        ulong elapsed = Time.GetTicksMsec() - _started;
        if (elapsed > 40000) { FailCheck("timeout"); return; }
        if (_passed) { if (Time.GetTicksMsec() >= _completeAt) GetTree().Quit(); return; }
        if (_stage == 0 && elapsed > 550)
        {
            ClickButton("编辑队伍   /   Showdown"); _stage = 1;
        }
        else if (_stage == 1 && elapsed > 1150)
        {
            Snap("builder"); ClickButton("应用并保存成员"); ClickButton("导入文本"); ClickButton("返回大厅");
            var options = _page!.GetChildren().OfType<OptionButton>().ToArray();
            int[] indices = _quick ? [1, 0, 0, 2, 0, 0] : [0, 1, 1, 1, 2, 1];
            for (int i = 0; i < indices.Length; i++)
            {
                options[i].Select(indices[i]);
                options[i].EmitSignal(OptionButton.SignalName.ItemSelected, indices[i]);
            }
            if (_rules != (_quick ? new RoomRules(6) : new RoomRules(3, false, true, Weather.Rain, Terrain.Electric, 200))) FailCheck("rules UI");
            if (!_quick)
            {
                var args = OS.GetCmdlineUserArgs();
                int m = Array.IndexOf(args, "--map");
                int map = (int)(m >= 0 ? Enum.Parse<ArenaId>(args[m + 1]) :
                    _fourTest ? ArenaId.Glacier : _doubleTest ? ArenaId.Caldera : _testPort > 0 ? ArenaId.Harbor : ArenaId.Creek);
                options[7].Select(map); options[7].EmitSignal(OptionButton.SignalName.ItemSelected, map);
                if ((int)_rules.Map != map) FailCheck("arena UI");
                if (_testPort > 0)
                {
                    options[2].Select(4); options[2].EmitSignal(OptionButton.SignalName.ItemSelected, 4);
                    if (_rules.Lighting != DayPhase.Cycle) FailCheck("cycle UI");
                }
            }
            if (_doubleTest)
            {
                int format = _fourTest ? 3 : 2;
                options[0].Select(format); options[0].EmitSignal(OptionButton.SignalName.ItemSelected, format);
                if (_rules.Count != 4 || _rules.FourPlayers != _fourTest) FailCheck("doubles UI");
                options[4].Select((int)Weather.Sandstorm); options[4].EmitSignal(OptionButton.SignalName.ItemSelected, (int)Weather.Sandstorm);
                options[5].Select(0); options[5].EmitSignal(OptionButton.SignalName.ItemSelected, 0);
                string set = (ExpectedSeat & 1) == 0 ? "Ampharos\nAbility: Static\n- Thunderbolt\n- Helping Hand" : "Shedinja\nAbility: Wonder Guard\n- Shadow Ball";
                _roster = _codec.Import(string.Join("\n\n", Enumerable.Repeat(set, 6)));
            }
            if (_testPort > 0)
            {
                options[6].Select(1);
                options[6].EmitSignal(OptionButton.SignalName.ItemSelected, 1);
                if (_rules.Gimmicks != GimmickRuleSet.FreeForAll) FailCheck("free battle UI");
                options[4].Select((int)Weather.Sandstorm); options[4].EmitSignal(OptionButton.SignalName.ItemSelected, (int)Weather.Sandstorm);
                options[5].Select(0); options[5].EmitSignal(OptionButton.SignalName.ItemSelected, 0);
                if (_testRole == "host") _roster[0] = _roster[0] with { Item = "absolite" };
                if (_testRole == "guest") _roster = _codec.Import(string.Join("\n\n", Enumerable.Repeat("Shedinja @ Ghostium Z\nAbility: Wonder Guard\n- Shadow Ball", 6)));
            }
            _stage = 2;
        }
        else if (_stage == 2 && elapsed > 1600)
        {
            Snap("lobby");
            if (_quick) ClickButton("快速匹配   ·   标准规则");
            else if (_testRole == "host") ClickButton("创建私人房间");
            else
            {
                if (_fourTest && ExpectedSeat is 1 or 3 && !File.Exists(TestFile(ExpectedSeat == 1 ? "ally.ready" : "guest.ready"))) return;
                if (!File.Exists(TestFile("code"))) return;
                _code = File.ReadAllText(TestFile("code")); if (_code.Length != 6) return;
                ClickButton("加入私人房间");
            }
            _stage = 3;
        }
        else if (_stage == 4 && Time.GetTicksMsec() - _selectTime > 650)
        {
            Snap("preview"); Press(Key.Enter); _stage = 5;
        }
        else if (Online && !_passed)
        {
            if (_doubleTest) { DoublesOnlineCheck(); return; }
            if (_testPort > 0) { ImpairedCheck(); return; }
            if (!_attacked) { Press(Key.Q); _attacked = true; }
            if (World.ActiveTicks > 20) Press(Key.Q, false);
            if (World.ActiveTicks > 80 && !_usedBag) { Snap("battle"); Press(Key.Z); _usedBag = true; }
            if (World.ActiveTicks > 180 && !_switched) { Press(LocalSide == 0 ? Key.F1 : Key.F2); _switched = true; }
            if (World.ActiveTicks > 250 && _hit && World.Units[0].Build.Species.Id == "scizor" && World.Units[1].Build.Species.Id == "greninja"
                && World.Teams.All(t => _quick ? t.Bag.Cooldown > 0 : t.Bag.Cooldown == 0))
            {
                if (_completeAt == 0)
                {
                    File.WriteAllText(TestFile(_testRole! + ".ok"), "ok");
                    _completeAt = Time.GetTicksMsec();
                }
                if (!File.Exists(TestFile(_testRole == "host" ? "guest.ok" : "host.ok"))) return;
                GD.Print($"ONLINE PASS role={_testRole} side={LocalSide} count={World.TeamSize} tick={World.Tick} damage=true switches=2 bag={_quick}");
                _passed = true; _completeAt = Time.GetTicksMsec() + 300;
            }
        }
    }
    private void DoublesOnlineCheck()
    {
        if (_lastReplay != null)
        {
            int mask = (1 << World.Players) - 1;
            if (_moveMask != mask || _castMask != mask || !_fourTest && !(_helpSeen && _controlSeen) || World.Winner != 0)
            { FailCheck($"movement={_moveMask} casts={_castMask} help={_helpSeen} control={_controlSeen} winner={World.Winner}"); return; }
            _expectedTick = World.Tick; Press(Key.P); Press(Key.Tab); Press(Key.Tab); return;
        }
        if (World.Phase != BattlePhase.Active) return;
        if (!_ordered)
        {
            Press(Key.B);
            _Input(new InputEventKey { Keycode = Key.Key2, Pressed = true, ShiftPressed = true });
            if (_fourTest) { Press(Key.Tab); if (LocalSide != ExpectedSeat) FailCheck("seat stolen"); }
            _ordered = true;
        }
        // Wait for Helping Hand to resolve before the attack can consume it or Tab changes the AI owner.
        if (!_fourTest && !_helpSeen) return;
        if (!_attacked)
        {
            Press(Key.W); Press(Key.Q); _attacked = true;
        }
        // Heavy first-frame compilation can batch several inputs into a single server tick.
        // Release movement only after the authoritative frames show this seat moving.
        if (++_motionStage == 8) Press(Key.Q, false);
        if ((_moveMask & (1 << PlayerSeat)) == 0) { Press(Key.W); return; }
        Press(Key.W, false);
        if (_motionStage >= 15 && !_switched) { Snap("battle"); Press(Key.Tab); _switched = true; }
    }
    // Measure every rendered pair, including frames with zero or several physics steps.
    private void MeasureMotion()
    {
        if (_testPort == 0) return;
        if (World.ActiveTicks is >= 60 and <= 75 && !_blink)
            _settledError = Math.Max(DisplayPoint(0).DistanceTo(Point(World.Units[0])), DisplayPoint(1).DistanceTo(Point(World.Units[1])));
        if (World.ActiveTicks < 55)
        {
            var point = DisplayPoint(LocalSide);
            if (_prior is { } prior) _largestStep = Math.Max(_largestStep, prior.DistanceTo(point));
            _prior = point;
            var enemy = DisplayPoint(1 - LocalSide);
            if (_priorEnemy is { } previous) _largestStep = Math.Max(_largestStep, previous.DistanceTo(enemy));
            _priorEnemy = enemy;
        }
    }
    private long _expectedTick;
    private bool _captured;
    private void CheckPlayback()
    {
        if (!Watching || Field.Map != _rules.Map || Field.Time != _rules.Lighting) { FailCheck("replay arena"); return; }
        if (!_captured && _playback!.Played >= 42) { Snap("playback"); _captured = true; }
        if (!Finished) return;
        if (World.Tick != _expectedTick || World.Winner != 0 || _playback!.Played != _playback.Total) { FailCheck("replay divergence"); return; }
        int frames = _playback.Played;
        if (_doubleTest)
        {
            if (PlayerSeat != ExpectedSeat || World.FourPlayers != _fourTest || World.Units.Count != 4) { FailCheck("replay seats"); return; }
            GD.Print($"ONLINE PASS role={_testRole} side={PlayerSeat} players={World.Players} movement={_moveMask} casts={_castMask} ticks={frames} winner=0 replay=verified");
            _passed = true; GetTree().Quit(); return;
        }
        Press(Key.Enter);
        ClickButton("播放选中录像");
        if (_playback?.Total != frames || _playback.Played != 0) { FailCheck("replay library"); return; }
        Press(Key.Escape);
        GD.Print($"ONLINE PASS role={_testRole} ticks={frames} winner=0 mega=true tera=true z=true max=true blink=true predictedDodge=true maxStep={_largestStep:F3}m settled={_settledError:F3}m replay=verified");
        _passed = true; GetTree().Quit();
    }
    private void ImpairedCheck()
    {
        if (_lastReplay != null)
        {
            if (!_zReleased || !_maxSeen || !_transformed || !_blink || !_dodge || !_predicted || !_walking || !_delayObserved || _largestStep > .65f || _settledError > .10f || World.Winner != 0)
            { FailCheck($"z={_zReleased} max={_maxSeen} transformed={_transformed} blink={_blink} dodge={_dodge} predict={_predicted} walk={_walking} delay={_delayObserved} maxStep={_largestStep} settled={_settledError}"); return; }
            _expectedTick = World.Tick;
            Snap("result"); Press(Key.P);
            if (_playback == null || Field.Map != _rules.Map || Field.Time != _rules.Lighting) { FailCheck("playback did not open"); return; }
            Press(Key.Space); ReplayTick();
            if (_playback.Played != 0) { FailCheck("pause"); return; }
            var initial = Lens.Position;
            _Input(new InputEventMouseButton { Pressed = true, ButtonIndex = MouseButton.WheelUp });
            Field.Pan(Vector3.Right, 0);
            Field.Update(DisplayPoint(0), DisplayPoint(1), 0);
            if (Field.FreeView == null || initial.DistanceTo(Lens.Position) < 1) { FailCheck("free camera"); return; }
            Press(Key.Home);
            if (Field.FreeView != null || !Lens.Position.IsEqualApprox(initial)) { FailCheck("follow camera"); return; }
            Press(Key.Space); Press(Key.Tab); Press(Key.Tab);
            return;
        }
        if (_prediction == null || World.Phase != Core.Combat.BattlePhase.Active) return;
        if (World.ActiveTicks < 55)
        {
            if (_prediction.Motion.IsDodging && !World.Units[LocalSide].IsDodging) _predicted = true;
        }
        // The first replacement can enter just before a sand pulse. Use the final full interval.
        if (LocalSide == 1 && !_maxSent && World.Teams[1].Alive == 1 && World.CanActivate(1, Gimmick.Dynamax))
        { Press(Key.K); _maxSent = true; }
        if (!_activated) { Press(LocalSide == 0 ? Key.G : Key.H); _activated = true; }
        if (_motionStage == 0 && World.ActiveTicks >= 16 && _transformed) { Press(Key.W); _motionStage++; }
        else if (_motionStage == 1 && _walking && World.ActiveTicks >= 26) { Press(Key.Alt); _motionStage++; }
        else if (_motionStage == 2 && World.ActiveTicks >= 36) { Press(Key.Alt, false); Press(Key.W, false); _motionStage++; }
        else if (_motionStage == 3 && World.ActiveTicks >= 55) { if (LocalSide == 1) Press(Key.J); Press(LocalSide == 0 ? Key.E : Key.Q); _motionStage++; }
        else if (_motionStage == 4 && World.ActiveTicks >= 61) { Press(Key.E, false); Press(Key.Q, false); _motionStage++; }
    }
    private ulong _selectTime;
    private void ObserveCheck(Notice n)
    {
        if (n.Kind == "waiting" && !_quick)
        {
            if (_testRole == "host" && !File.Exists(TestFile("code"))) File.WriteAllText(TestFile("code"), n.Code);
            if (_fourTest) File.WriteAllText(TestFile(_testRole + ".ready"), "ok");
        }
        if (n.Kind == "preview")
        {
            if (!_quick && ExpectedSeat != n.Side || n.Rules != _rules) { FailCheck("wrong side or rules"); return; }
            Press(Key.Key1); Press(Key.Key2); if (!_fourTest) Press(Key.Key3);
            if (_doubleTest && !_fourTest) Press(Key.Key4);
            if (_quick) { Press(Key.Key4); Press(Key.Key5); Press(Key.Key6); }
            _selectTime = Time.GetTicksMsec(); _stage = 4;
        }
        if (n.Kind == "start" && (World.Weather != _rules.Weather || World.Terrain != _rules.Terrain || Field.Time != _rules.Lighting || Field.Map != _rules.Map ||
            BagEnabled != _rules.Items || World.TeamSize != _rules.Count)) FailCheck("rules not applied");
        if (n.Kind == "frames" && _doubleTest)
        {
            foreach (var frame in n.Frames!) for (int i = 0; i < frame.Length; i++)
            {
                if (frame[i].Z < 0 && World.Units[i].Position.Z != (i < 2 ? 2050 : -2050)) _moveMask |= 1 << i;
                if (_fourTest && (frame[i].PartnerLead || frame[i].PartnerSkill != null || frame[i].Stance != default)) FailCheck("unexpected AI command");
            }
            foreach (var e in n.Events!.SelectMany(events => events)) if (e.Action == "play_telegraph" && e.Slot < World.Players && e.MoveId != "helpinghand") _castMask |= 1 << e.Slot;
            _helpSeen |= World.Units[0].HelpingTicks > 0;
            _controlSeen |= World.Controlled(PlayerSeat) == (PlayerSeat ^ 2) && World.Partner(PlayerSeat).Stance == PartnerStance.DefensiveDodge;
        }
        if (n.Kind == "frames" && _testPort > 0)
        {
            _zReleased |= n.Events!.Any(events => events.Any(e => e is { Action: "z_release", Slot: 1 }));
            _maxSeen |= World.Units[1].IsDynamaxed;
            _transformed |= World.Units[0].IsMega && World.Units[1].Build.TeraType == "Bug";
            _delayObserved |= n.Delays!.Any(d => d.Left > 0 && d.Right > 0);
            _blink |= n.Events!.Any(events => events.Any(e => e.Action == "blink"));
            _dodge |= World.Units[LocalSide].IsDodging;
            _walking |= n.Frames!.Any(pair => pair[LocalSide].Z < 0 && !pair[LocalSide].Dodge) && World.Units[LocalSide].Position.Z != (LocalSide == 0 ? 1250 : -550);
            if (World.ActiveTicks == 60) GD.Print($"UDP RTT={Rtt}ms rewind={n.Delays![0]} corrections={_prediction!.Corrections}");
        }
        if (n.Kind == "frames" && World.Units.All(u => u.Hp < u.MaxHp)) _hit = true;
    }
}
