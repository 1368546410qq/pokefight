using System;
using System.IO;
using System.Linq;
using Godot;
using PokeFight.Core.Net;
using PokeFight.Core.Formulas;
using File = System.IO.File;

namespace PokeFight.Client;

// Two independent Godot processes. Only the room code and completion signals use the test directory.
public partial class Main
{
    private string? _testRole;
    private string _folder = "";
    private ulong _started, _completeAt;
    private int _stage;
    private bool _quick, _attacked, _switched, _hit, _passed, _usedBag;
    private string TestFile(string name) => Path.Combine(_folder, name);
    private void InitOnlineCheck(string[] args)
    {
        int pos = Array.IndexOf(args, "--online-test");
        _testRole = args[pos + 1]; _folder = args[pos + 2]; _address = args[pos + 3];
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
            Snap("lobby"); ClickButton("编辑队伍   /   Showdown"); _stage = 1;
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
            _stage = 2;
        }
        else if (_stage == 2 && elapsed > 1600)
        {
            if (_quick) ClickButton("快速匹配   ·   标准规则");
            else if (_testRole == "host") ClickButton("创建私人房间");
            else
            {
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
    private ulong _selectTime;
    private void ObserveCheck(Notice n)
    {
        if (n.Kind == "waiting" && !_quick) File.WriteAllText(TestFile("code"), n.Code);
        if (n.Kind == "preview")
        {
            if (!_quick && (_testRole == "host" ? 0 : 1) != n.Side || n.Rules != _rules) { FailCheck("wrong side or rules"); return; }
            Press(Key.Key1); Press(Key.Key2); Press(Key.Key3);
            if (_quick) { Press(Key.Key4); Press(Key.Key5); Press(Key.Key6); }
            _selectTime = Time.GetTicksMsec(); _stage = 4;
        }
        if (n.Kind == "start" && (World.Weather != _rules.Weather || World.Terrain != _rules.Terrain || Field.Night != _rules.Night ||
            BagEnabled != _rules.Items || World.TeamSize != _rules.Count)) FailCheck("rules not applied");
        if (n.Kind == "frames" && World.Units.All(u => u.Hp < u.MaxHp)) _hit = true;
    }
}
