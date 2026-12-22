using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;

namespace PokeFight.Client;

internal enum LabAction
{
    Player, Target, Response, Weather, Terrain, Map, Time, Cooldowns, Retaliate,
    Pause, Step, Reset, Reload, Exit, Q, E, R, F
}

internal sealed class SkillLab(DataRegistry data, ArenaId map, DayPhase time, BattleWorld preview)
{
    public readonly BattleWorld Preview = preview;
    public DataRegistry Data = data;
    public ArenaId Map = map;
    public DayPhase Time = time;
    public Weather Weather;
    public Terrain Terrain;
    public string Player = "absol", Target = "arcanine", Response = "aurasphere";
    public readonly string[] Slots = ["thunder", "aurasphere", "suckerpunch", "earthquake"];
    public readonly Queue<(long Frame, string Message, int Side)> Events = [];
    public SkillSandbox Session = null!;
    public bool Free = true, Respond;
    public int Selected, Damage;
    public string Notice = "";
    public long NoticeUntil;
    public void Announce(string message)
    {
        Notice = message;
        NoticeUntil = Session.World.ActiveTicks + 240;
    }

    public void Observe()
    {
        var world = Session.World;
        if (world.Units[0].Skills.Cast is { } cast) Selected = cast.Slot;
        foreach (var ev in world.Events)
        {
            if (ev.Action == "projectile") continue;
            if (ev.Action == "hit" && ev.Slot == 0) Damage += ev.Damage;
            string action = ev.Action switch
            {
                "hit" => $"命中  −{ev.Damage} HP",
                "heal" => $"回复  +{ev.Damage} HP",
                "hazard" => $"持续伤害  −{ev.Damage} HP",
                _ => ev.Action
            };
            Events.Enqueue((world.ActiveTicks, action, ev.Slot));
            if (Events.Count > 5) Events.Dequeue();
        }
    }
}

public partial class Main
{
    internal SkillLab? Lab { get; private set; }
    private string _labRoot = "", _labData = "";
    private bool _singleStep;
    private void InitSandbox(string root)
    {
        _labRoot = root;
        if (_page != null || _testRole != null) return;
        var args = OS.GetCmdlineUserArgs();
        const string option = "--sandbox-data=";
        string? directory = args.FirstOrDefault(a => a.StartsWith(option, StringComparison.Ordinal))?[option.Length..];
        _labData = string.IsNullOrWhiteSpace(directory) ? Path.Combine(root, "data") : Path.GetFullPath(directory, root);
        if (args.Contains("--sandbox-test")) _labCheck = 0;
        else if (args.Contains("--sandbox")) OpenSandbox();
    }

    private void OpenSandbox()
    {
        if (!Preview || Online || Watching || _page != null) return;
        Lab = new(_data, _offlineMap, _offlineTime, World);
        ResetControl(0);
        ResetItemInput();
        try
        {
            foreach (string id in _data.CustomMoves) MoveDiagnostics.ValidateForBattle(_data.Moves[id].Realtime);
            RestartLab();
        }
        catch (InvalidDataException e)
        {
            RestartLab(DataRegistry.Load(Path.Combine(_labRoot, "data", "generated"), null));
            Lab.Announce("精修校验失败，沙盒已改用兜底  ·  " + e.Message);
        }
        if (_labData != Path.Combine(_labRoot, "data")) ReloadLab(_labData);
    }

    private void RestartLab(DataRegistry? reload = null, string heldItem = "")
    {
        var lab = Lab!;
        var session = new SkillSandbox(reload ?? lab.Data, lab.Map, lab.Player, lab.Target, lab.Slots, lab.Response, heldItem);
        if (reload != null) lab.Data = reload;
        lab.Session = session;
        session.SetFreeCooldowns(lab.Free);
        World = session.World;
        World.SetWeather(lab.Weather, int.MaxValue);
        World.SetTerrain(lab.Terrain, int.MaxValue);
        Field.Bind(World, lab.Map, lab.Time);
        lab.Damage = 0;
        lab.Events.Clear();
        lab.Notice = "";
        lab.Respond = _singleStep = false;
        _controls = new();
        ClearStage();
        SyncFighters();
        FrameBattle(0, true);
    }

    private void ReloadLab(string dataPath)
    {
        try
        {
            var data = DataRegistry.Load(dataPath);
            if (!_data.Species.Keys.ToHashSet().SetEquals(data.Species.Keys) || !_data.Moves.Keys.ToHashSet().SetEquals(data.Moves.Keys))
                throw new InvalidDataException("图鉴或招式 ID 集合已改变，请重启客户端");
            foreach (string id in data.CustomMoves) MoveDiagnostics.ValidateForBattle(data.Moves[id].Realtime);
            RestartLab(data);
            Lab!.Announce($"重载成功  ·  {data.CustomMoves.Count} 份精修");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or
                                  InvalidOperationException or ArgumentException or FormatException or KeyNotFoundException)
        {
            if (_labCheck == null) GD.PushWarning(e.Message);
            Lab!.Announce("重载失败，沿用原数据  ·  " + e.Message.Replace(dataPath, ""));
        }
    }

    private void SandboxInput(InputEvent ev)
    {
        if (_page != null)
        {
            if (ev is InputEventKey { Pressed: true, Keycode: Key.Escape }) ClosePage();
            return;
        }
        if (ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
        {
            foreach (var action in Enum.GetValues<LabAction>())
                if (BattleHud.LabButton(action).HasPoint(click.Position)) { LabCommand(action); return; }
        }
        if (ev is InputEventKey { Pressed: true, Echo: false } key)
        {
            LabAction? command = key.Keycode switch
            {
                Key.Escape => LabAction.Exit, Key.P => LabAction.Pause, Key.Period => LabAction.Step,
                Key.Enter => LabAction.Reset, Key.F5 => LabAction.Reload, Key.G => LabAction.Retaliate,
                Key.C => LabAction.Cooldowns, Key.N => LabAction.Time, _ => null
            };
            if (command != null) { LabCommand(command.Value); return; }
        }
        if (ev is InputEventMouseMotion motion && (motion.Position.X < 244 || motion.Position.X > 1002 ||
            motion.Position.Y < 120 || motion.Position.Y > 605)) return;
        _controls.Receive(ev);
    }

    private void LabCommand(LabAction command)
    {
        var lab = Lab!;
        switch (command)
        {
            case LabAction.Exit:
                World = lab.Preview;
                Lab = null;
                Frozen = false;
                _controls = new();
                ClearStage();
                Field.Bind(World, _offlineMap, _offlineTime);
                Field.Update(Point(World.Teams[0].Roster[0]), Point(World.Teams[1].Roster[0]), 0, true);
                break;
            case LabAction.Reset: RestartLab(); break;
            case LabAction.Reload: ReloadLab(_labData); break;
            case LabAction.Cooldowns: lab.Session.SetFreeCooldowns(lab.Free = !lab.Free); break;
            case LabAction.Pause: Frozen = !Frozen; _singleStep = false; break;
            case LabAction.Step: Frozen = _singleStep = true; break;
            case LabAction.Retaliate: lab.Respond = true; break;
            case LabAction.Weather:
                lab.Weather = (Weather)(((int)World.Weather + 1) % Skies.Length);
                World.SetWeather(lab.Weather, int.MaxValue);
                break;
            case LabAction.Terrain:
                lab.Terrain = (Terrain)(((int)World.Terrain + 1) % Grounds.Length);
                World.SetTerrain(lab.Terrain, int.MaxValue);
                break;
            case LabAction.Map:
                lab.Map = (ArenaId)(((int)lab.Map + 1) % ArenaStage.Names.Length);
                RestartLab();
                break;
            case LabAction.Time:
                Field.Time = lab.Time = (DayPhase)(((int)lab.Time + 1) % ArenaStage.Times.Length);
                break;
            default: OpenLabPicker(command); break;
        }
    }

    private void SandboxTick(double delta)
    {
        if (_page != null || Finished || Frozen && !_singleStep) return;
        _singleStep = false;
        var lab = Lab!;
        var before = Point(World.Units[0]);
        var input = _controls.Read(Lens, World.Units[0], World.Units[1]);
        if (input.Skill is int i)
        {
            lab.Selected = i;
            if (lab.Slots[i] is "sleeptalk" or "snore" && World.Units[0].Build.Status != MajorStatus.Sleep)
                lab.Announce("该招式需要睡眠状态，可将陪练的反击改为蘑菇孢子（spore）后按 G");
        }
        lab.Session.Step(input, lab.Respond);
        lab.Respond = false;
        lab.Observe();
        RenderStep(delta, before);
    }
}
