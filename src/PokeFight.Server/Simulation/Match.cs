using PokeFight.Core.Combat;
using PokeFight.Core.Data;
using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Net;
using PokeFight.Core.Profiles;

namespace PokeFight.Server.Simulation;

public sealed class Match(DataRegistry data, MatchSetup setup, Action<int, Notice> send, TrainerSummary[]? trainers = null, Action? onBeforeResult = null)
{
    private long _started;
    private readonly BattleWorld _world = setup.Preview(data);
    private readonly FrameInput[] _pending = new FrameInput[setup.Rules.Players];
    private readonly List<Rewind> _delays = new(2);
    private readonly int[] _ack = new int[setup.Rules.Players];
    private readonly byte[] _delay = new byte[setup.Rules.Players];
    private readonly int[] _age = new int[setup.Rules.Players];
    private readonly List<SkillEvent[]> _events = new(2);
    private readonly List<FrameInput[]> _frames = new(2);
    public bool Finished => _world.Phase == BattlePhase.Finished;
    public int? Winner => _world.Winner;

    public void Preview()
    {
        for (int side = 0; side < _world.Players; side++)
            send(side, new("preview", Side: side, Rules: setup.Rules,
                Opponent: _world.Teams.Where((_, i) => (i & 1) != (side & 1)).SelectMany(t => t.Roster).Select(u => u.Build.Species.Id).ToArray(), Remaining: _world.PauseTicks, Ally: _world.FourPlayers ? setup.Teams[side ^ 2].Take(3).Select(t => t.Species).ToArray() : null, Trainers: trainers));
    }

    private void Countdown()
    {
        for (int side = 0; side < _world.Players; side++)
            send(side, new("clock", Remaining: _world.PauseTicks, Ready: _world.Teams.Where((_, i) => i != side).All(t => t.Confirmed)));
    }

    private void Broadcast(Notice notice)
    {
        for (int i = 0; i < _world.Players; i++) send(i, notice with { Side = i, Ack = _ack[i] });
    }
    public void Input(int side, ClientInputPacket sample, int rtt)
    {
        if (_world.Phase == BattlePhase.TeamPreview || Finished || sample.Tick <= _ack[side] ||
            sample.Tick > _world.Tick - _started + 120) return;
        _ack[side] = sample.Tick;
        _delay[side] = Rewind.FromRtt(rtt);
        Receive(side, new("input", Input: sample.Input));
    }

    private void Start()
    {
        _started = _world.Tick;
        var order = _world.Teams.Take(_world.Players).Select(t => t.Order.ToArray()).ToArray();
        Broadcast(new("start", Start: new(setup, order, (int)_world.Tick), State: MatchState.Read(_world)));
    }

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
        if (!Enum.IsDefined(f.Stance) || f.PartnerSkill is < 0 or > 3 || !Enum.IsDefined(f.GimmickTrigger) || f.X is < -1000 or > 1000 || f.Z is < -1000 or > 1000 || f.Skill is < 0 or > 3 ||
            f.SwitchTo is < 1 or > 5 || f.PivotTo is < 0 or > 5 || f.ItemSlot is < 0 or > 2 ||
            f.ItemTarget is < 0 or > 5 || f.Aim is { X: < -100000 or > 100000 } or { Z: < -100000 or > 100000 }) return;
        // Coalesce bursts without dropping a key press or extending a one-shot into the next tick.
        if (!_world.Doubles || _world.FourPlayers) f = f with { PartnerLead = false, PartnerSkill = null, Stance = default };
        var prev = _pending[side].PartnerLead == f.PartnerLead ? _pending[side] : default;
        _pending[side] = f with
        {
            Jump = f.Jump || prev.Jump && _age[side] == 0,
            Dodge = f.Dodge || prev.Dodge && _age[side] == 0,
            GimmickTrigger = f.GimmickTrigger == Gimmick.None ? prev.GimmickTrigger : f.GimmickTrigger,
            Skill = f.Skill ?? prev.Skill,
            PartnerSkill = f.PartnerSkill ?? prev.PartnerSkill,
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
        for (int i = 0; i < _world.Players; i++)
            _pending[i] = ++_age[i] >= 12 ? new(PartnerLead: pair[i].PartnerLead, Stance: pair[i].Stance) : pair[i] with
            { GimmickTrigger = Gimmick.None, Skill = null, PartnerSkill = null, SwitchTo = null, PivotTo = null, ItemSlot = null, ItemTarget = 0 };
        var delay = new Rewind(_delay[0], _delay[1], _delay.ElementAtOrDefault(2), _delay.ElementAtOrDefault(3));
        _world.Step(pair, rewind: delay);
        _delays.Add(delay);
        _frames.Add(pair);
        _events.Add(_world.Events.ToArray());
        if (_frames.Count == 2 || Finished)
        {
            if (Finished) onBeforeResult?.Invoke();
            Broadcast(new("frames", Frames: _frames.ToArray(), Events: _events.ToArray(), Delays: _delays.ToArray(), State: MatchState.Read(_world)));
            _frames.Clear();
            _events.Clear();
            _delays.Clear();
        }
    }
}
