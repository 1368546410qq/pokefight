using PokeFight.Core.Combat;
using PokeFight.Core.Data;
using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Net;

namespace PokeFight.Server.Simulation;

public sealed class Match(DataRegistry data, MatchSetup setup, Action<int, Notice> send)
{
    private readonly BattleWorld _world = setup.Preview(data);
    private readonly FrameInput[] _pending = new FrameInput[2];
    private readonly int[] _age = new int[2];
    private readonly List<SkillEvent[]> _events = new(2);
    private readonly List<FrameInput[]> _frames = new(2);
    public bool Finished => _world.Phase == BattlePhase.Finished;

    public void Preview()
    {
        for (int side = 0; side < 2; side++)
            send(side, new("preview", Side: side, Rules: setup.Rules,
                Opponent: setup.Teams[1 - side].Select(x => x.Species).ToArray(), Remaining: _world.PauseTicks));
    }

    private void Countdown()
    {
        for (int side = 0; side < 2; side++)
            send(side, new("clock", Remaining: _world.PauseTicks, Ready: _world.Teams[1 - side].Confirmed));
    }

    private void Broadcast(Notice notice) { send(0, notice); send(1, notice with { Side = 1 }); }
    private void Start() => Broadcast(new("start", Start: new(setup,
        _world.Teams.Select(t => t.Order.ToArray()).ToArray(), (int)_world.Tick), State: MatchState.Read(_world)));

    public void Receive(int side, Command cmd)
    {
        if (_world.Phase == BattlePhase.TeamPreview)
        {
            if (cmd.Kind != "pick" || cmd.Picks is null || !_world.ConfirmTeam(side, cmd.Picks, cmd.Confirm))
            { send(side, new("error", "出战顺序无效或已经锁定")); return; }
            if (_world.Phase == BattlePhase.Active) Start();
            else if (cmd.Confirm) Countdown();
            return;
        }
        if (cmd.Kind != "input" || cmd.Input is not { } f || Finished) return;
        if (f.X is < -1000 or > 1000 || f.Z is < -1000 or > 1000 || f.Skill is < 0 or > 3 ||
            f.SwitchTo is < 1 or > 5 || f.PivotTo is < 0 or > 5 || f.ItemSlot is < 0 or > 2 ||
            f.ItemTarget is < 0 or > 5 || f.Aim is { X: < -100000 or > 100000 } or { Z: < -100000 or > 100000 }) return;
        // Coalesce bursts without dropping a key press or extending a one-shot into the next tick.
        var prev = _pending[side];
        _pending[side] = f with
        {
            Jump = f.Jump || prev.Jump && _age[side] == 0,
            Dodge = f.Dodge || prev.Dodge && _age[side] == 0,
            Skill = f.Skill ?? prev.Skill,
            SwitchTo = f.SwitchTo ?? prev.SwitchTo,
            PivotTo = f.PivotTo ?? prev.PivotTo,
            ItemSlot = f.ItemSlot ?? prev.ItemSlot,
            ItemTarget = f.ItemSlot.HasValue ? f.ItemTarget : prev.ItemTarget
        };
        _age[side] = 0;
    }

    public void Step()
    {
        if (Finished) return;
        if (_world.Phase == BattlePhase.TeamPreview)
        {
            _world.Step();
            if (_world.Phase == BattlePhase.Active) Start();
            else if (_world.PauseTicks % 60 == 0) Countdown();
            return;
        }
        var pair = _pending.ToArray();
        for (int i = 0; i < 2; i++)
            _pending[i] = ++_age[i] >= 12 ? default : pair[i] with
            { Skill = null, SwitchTo = null, PivotTo = null, ItemSlot = null, ItemTarget = 0 };
        _world.Step(pair);
        _frames.Add(pair);
        _events.Add(_world.Events.ToArray());
        if (_frames.Count == 2 || Finished)
        {
            Broadcast(new("frames", Frames: _frames.ToArray(), Events: _events.ToArray(), State: MatchState.Read(_world)));
            _frames.Clear();
            _events.Clear();
        }
    }
}
