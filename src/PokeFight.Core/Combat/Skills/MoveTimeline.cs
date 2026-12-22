using System.Text.Json;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat.Skills;

public readonly record struct SkillEvent(int Slot, string MoveId, string Action, AimPoint Point,
    int? Target = null, int Damage = 0);

public sealed class MoveTimeline
{
    public CompiledMoveDef Move { get; }
    public int Slot { get; }
    public int ChargeTicks { get; }
    public int Elapsed { get; private set; }
    public bool Released { get; private set; }
    public AimPoint Aim { get; internal set; }
    public CastWheel Wheel { get; internal set; }
    internal PokemonEntity? LockedTarget { get; set; }
    internal bool SelfBoosted { get; set; }
    internal bool Helped { get; set; }
    internal bool OrbPaid { get; set; }
    internal int StoredDamage;
    internal PokemonEntity? LastAttacker;
    internal int Delay { get; set; }
    internal int DiveTicks { get; set; }
    internal MoveTimeline MovementCopy() => (MoveTimeline)MemberwiseClone();
    private int _cursor;
    private bool _hold;
    internal static int Ticks(double seconds) => (int)Math.Ceiling(seconds * BattleWorld.TickRate - 1e-8);

    internal MoveTimeline(PokemonEntity unit, int slot, FrameInput input, CompiledMoveDef? called = null)
    {
        Slot = slot;
        Move = called ?? unit.Skills.Moves[slot];
        // Cap the speed bonus at 10% and preserve explicit priority windups.
        int speed = unit.EffectiveSpeed;
        double bonus = Move.Priority == 0 ? Math.Clamp((speed - 100) / 1000d, 0, .1) : 0;
        ChargeTicks = unit.SolarCharge && Move.Id is "solarbeam" or "solarblade" ? 1 : Math.Max(1, Ticks(Move.ChargeTimeSec * (1 - bonus)));
        Aim = input.Aim ?? new(unit.Position.X + unit.Facing.X * 20, unit.Position.Z + unit.Facing.Z * 20);
        _hold = input.Hold;
    }

    internal bool Advance(FrameInput input)
    {
        _hold &= input.Hold;
        if (input.Aim is { } aim && (!Released || Move.Id == "fly" && DiveTicks == 0)) Aim = aim;
        if (!Released && Elapsed >= ChargeTicks - 1 && _hold) return false;
        Elapsed++;
        if (Released || Elapsed < ChargeTicks) return false;
        Released = true;
        return true;
    }

    internal bool TryNext(out JsonElement step)
    {
        var steps = Move.Realtime.Timeline;
        step = default;
        if (_cursor >= steps.Length) return false;
        step = steps[_cursor];
        double at = step.GetProperty("atSec").GetDouble();
        int due = at < Move.ChargeTimeSec ? Ticks(at) : ChargeTicks + Ticks(at - Move.ChargeTimeSec) + Delay;
        if (Elapsed < due) return false;
        _cursor++;
        return true;
    }
}
