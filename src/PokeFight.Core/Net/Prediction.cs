using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Net;

// Only the motion branch is speculative. HP, RNG, hits, casts and team changes stay on the confirmed world.
public sealed class Prediction
{
    private readonly BattleWorld _world;
    private int _side;
    public void SelectSlot(int slot)
    {
        if (slot == _side) return;
        _pending.Clear(); _side = slot; _owner = _world.Units[slot]; Motion = _owner.MovementCopy();
    }
    private PokemonEntity _owner;
    private readonly List<(ClientInputPacket Sample, Position End)> _pending = [];
    private int _sequence, _confirmed;
    public int Corrections { get; private set; }
    public int Pending => _pending.Count;
    public PokemonEntity Motion { get; private set; }
    public Prediction(BattleWorld world, int side)
    {
        _world = world; _side = side; _owner = world.Units[side]; Motion = _owner.MovementCopy();
    }
    public ClientInputPacket Predict(FrameInput input)
    {
        var sample = new ClientInputPacket(++_sequence, input);
        if (_pending.Count >= 120) _pending.RemoveAt(0);
        Advance(input);
        _pending.Add((sample, Motion.Position));
        return sample;
    }
    private void Advance(FrameInput input)
    {
        if (Motion.Hp == 0 || _world.Phase != BattlePhase.Active) return;
        var team = _world.Teams[_side];
        if (team.Phase != SwitchPhase.Ready || Motion.Build.Status is MajorStatus.Sleep or MajorStatus.Freeze) input = default;
        if (team.Bag.Remaining > 0 && team.Bag.User == _side && !input.Dodge) input = new(X: input.X * 2 / 5, Z: input.Z * 2 / 5);
        Motion.Skills.Prepare(Motion, input);
        Motion.Advance(input, _world.MovementArena);
        if (Motion.Skills.StunTicks > 0) Motion.Skills.StunTicks--;
        Motion.Skills.Cast?.Advance(input);
    }
    public void Confirm(int ack)
    {
        if (ack < _confirmed || ack > _sequence) throw new InvalidDataException("Input acknowledgement out of range");
        _confirmed = ack;
        var actual = _world.Units[_side];
        int acknowledged = _pending.FindLastIndex(x => x.Sample.Tick <= ack);
        if (acknowledged >= 0)
        {
            var end = _pending[acknowledged].End;
            var p = actual.Position;
            if (Math.Abs(end.X - p.X) > 20 || Math.Abs(end.Z - p.Z) > 20 || Math.Abs(end.Y - p.Y) > 20) Corrections++;
            _pending.RemoveRange(0, acknowledged + 1);
        }
        if (_owner != actual || _world.Phase != BattlePhase.Active) _pending.Clear();
        // Rebase even below the visual tolerance so stamina, action edges and collision state never drift.
        _owner = actual; Motion = actual.MovementCopy();
        for (int i = 0; i < _pending.Count; i++)
        {
            var sample = _pending[i].Sample;
            Advance(sample.Input);
            _pending[i] = (sample, Motion.Position);
        }
    }
}

public sealed class RemoteMotion
{
    public const double DelayTicks = 3.6;
    private readonly Queue<(long Tick, Position Point)> _samples = new();
    private double _cursor;
    private long _latest;
    public void Push(long tick, Position point, bool discontinuity = false)
    {
        if (_samples.Count > 0 && tick <= _latest) return;
        if (discontinuity) _samples.Clear();
        if (_samples.Count == 0) _cursor = tick - DelayTicks;
        _latest = tick;
        _samples.Enqueue((tick, point));
        while (_samples.Count > 16) _samples.Dequeue();
    }
    public Position Sample(double seconds)
    {
        double target = _latest - DelayTicks;
        _cursor = Math.Clamp(_cursor + seconds * BattleWorld.TickRate, target - 1, target + 2);
        while (_samples.Count > 1 && _samples.ElementAt(1).Tick <= _cursor) _samples.Dequeue();
        var a = _samples.Peek();
        if (_samples.Count == 1) return a.Point;
        var b = _samples.ElementAt(1);
        double t = Math.Clamp((_cursor - a.Tick) / (b.Tick - a.Tick), 0, 1);
        int Lerp(int x, int y) => (int)Math.Round(x + (y - x) * t);
        return new(Lerp(a.Point.X, b.Point.X), Lerp(a.Point.Y, b.Point.Y), Lerp(a.Point.Z, b.Point.Z));
    }
}
