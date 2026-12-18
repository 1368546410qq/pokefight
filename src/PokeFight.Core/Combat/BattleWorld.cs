using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

public enum BattlePhase { Active, TeamPreview, FaintSwitchPause }

// Candidates come from the authoritative simulation, never directly from player input.
public readonly record struct HitRequest(int Source, int Target, string MoveId, DamageContext? Context = null);

public sealed class BattleWorld
{
    public const int TickRate = 60;
    public const double DeltaSeconds = 1d / TickRate;
    private static readonly DamageContext DefaultDamage = new();
    private readonly List<PokemonEntity> _units = [];
    private readonly DataRegistry _data;
    private readonly DamageFormula _formula;
    private readonly Arena _arena;
    private readonly int _durabilityPercent;
    private uint _seed;
    public IReadOnlyList<PokemonEntity> Units { get; }
    public long Tick { get; private set; }
    public BattlePhase Phase { get; private set; }
    public int PauseTicks { get; private set; }

    public BattleWorld(DataRegistry data, Arena? arena = null, int durabilityPercent = 300, uint seed = 1)
    {
        if (durabilityPercent is <= 0 or > 10000) throw new ArgumentOutOfRangeException(nameof(durabilityPercent));
        _data = data;
        _formula = new(data);
        _arena = arena ?? new Arena();
        _durabilityPercent = durabilityPercent;
        _seed = seed;
        Units = _units.AsReadOnly();
    }

    public PokemonEntity Spawn(Combatant build, int x = 0, int z = 0)
    {
        var unit = new PokemonEntity(build, _arena, x, z, _durabilityPercent);
        _units.Add(unit);
        return unit;
    }

    public void Pause(BattlePhase phase, int ticks)
    {
        if (phase is not (BattlePhase.TeamPreview or BattlePhase.FaintSwitchPause))
            throw new ArgumentOutOfRangeException(nameof(phase));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ticks);
        Phase = phase;
        PauseTicks = ticks;
    }

    public void Step(FrameInput input) => Step([input]);

    // One call advances exactly 1/60 s. Slots follow spawn order. Missing inputs are neutral.
    public void Step(ReadOnlySpan<FrameInput> inputs = default, ReadOnlySpan<HitRequest> hits = default)
    {
        if (inputs.Length > _units.Count) throw new ArgumentException("Unknown input slot", nameof(inputs));
        Tick++;
        if (Phase != BattlePhase.Active)
        {
            if (--PauseTicks == 0) Phase = BattlePhase.Active;
            return;
        }
        for (int i = 0; i < _units.Count; i++) _units[i].Advance(i < inputs.Length ? inputs[i] : default, _arena);
        foreach (var hit in hits)
        {
            var source = _units[hit.Source];
            var target = _units[hit.Target];
            var move = _data.Moves[hit.MoveId];
            if (source.Hp == 0 || !target.CanBeHit(move.Realtime.Verticality)) continue;
            var context = hit.Context ?? DefaultDamage;
            target.TakeDamage(_formula.Calculate(source.Build, target.Build, move, context with
            {
                Critical = context.Critical ?? (NextRandom(24) == 0),
                Roll = context.Roll ?? (85 + NextRandom(16)),
                SourceAirborne = source.IsAirborne,
                TargetAirborne = target.IsAirborne
            }));
        }
    }

    private int NextRandom(uint exclusiveMax)
    {
        _seed = unchecked(1664525u * _seed + 1013904223u);
        return (int)(((ulong)_seed * exclusiveMax) >> 32);
    }
}
