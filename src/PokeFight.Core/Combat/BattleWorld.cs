using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

public enum BattlePhase { Active, TeamPreview, FaintSwitchPause, SwitchReady, Finished }

// Candidates come from the authoritative simulation, never directly from player input.
public readonly record struct HitRequest(int Source, int Target, string MoveId, DamageContext? Context = null)
{
    internal MoveTimeline? Cast { get; init; }
}

public sealed partial class BattleWorld
{
    public const int TickRate = 60;
    public const double DeltaSeconds = 1d / TickRate;
    private readonly List<SkillEvent> _events = [];
    private readonly List<IBattleEventHook> _hooks = [new GuardHook(), new CounterHook(), new AbilityHook(), new HeldItemHook(), new SwitchHook(), new PivotHook()];
    public IReadOnlyList<SkillEvent> Events => _events;
    // Rebuilt from each confirmed simulation step, including during replay.
    private readonly Dictionary<int, HitDetail> _hitDetails = [];
    public HitDetail HitAt(int eventIndex) => _hitDetails.GetValueOrDefault(eventIndex);

    public void RegisterHook(IBattleEventHook hook)
    {
        int index = _hooks.FindIndex(h => h.Priority < hook.Priority);
        _hooks.Insert(index < 0 ? _hooks.Count : index, hook);
    }
    private readonly List<PokemonEntity> _units = [];
    private readonly DataRegistry _data;
    private readonly DamageFormula _formula;
    private readonly Arena _arena;
    public int GroundHeight(PokemonEntity unit) => _arena.Floor(unit.Position.X, unit.Position.Z, unit.Radius);
    internal Arena MovementArena => _arena;
    private readonly int _durabilityPercent;
    private uint _seed;
    public IReadOnlyList<PokemonEntity> Units { get; }
    public long Tick { get; private set; }
    public BattlePhase Phase { get; private set; }
    public int PauseTicks { get; private set; }

    public bool AllowAffection { get; }
    public BattleWorld(DataRegistry data, Arena? arena = null, int durabilityPercent = 300, uint seed = 1, bool trainerItemsEnabled = true, GimmickRuleSet? gimmicks = null, bool allowAffection = false)
    {
        if (durabilityPercent is <= 0 or > 10000) throw new ArgumentOutOfRangeException(nameof(durabilityPercent));
        _data = data;
        _formula = new(data);
        _arena = arena ?? new Arena();
        _durabilityPercent = durabilityPercent;
        _seed = seed;
        TrainerItemsEnabled = trainerItemsEnabled;
        AllowAffection = allowAffection;
        Gimmicks = new(gimmicks ?? new());
        Units = _units.AsReadOnly();
    }

    public PokemonEntity Spawn(Combatant build, int x = 0, int z = 0, int? team = null, params string[] moves)
    {
        if (_teams.Length != 0) throw new InvalidOperationException("Team roster is locked.");
        var unit = new PokemonEntity(build, _arena, x, z, _durabilityPercent,
            team ?? _units.Count, moves.Select(id => _data.Moves[id]).ToArray());
        unit.EnteredAt = ActiveTicks;
        _units.Add(unit);
        foreach (var hook in _hooks) hook.OnSwitchIn(this, unit);
        return unit;
    }

    public void Pause(BattlePhase phase, int ticks)
    {
        if (_teams.Length != 0) throw new InvalidOperationException("Team phases are automatic.");
        if (phase is not (BattlePhase.TeamPreview or BattlePhase.FaintSwitchPause))
            throw new ArgumentOutOfRangeException(nameof(phase));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ticks);
        Phase = phase;
        PauseTicks = ticks;
    }

    public void Step(FrameInput input) => Step([input]);

    // One call advances exactly 1/60 s. Slots follow spawn order. Missing inputs are neutral.
    public void Step(ReadOnlySpan<FrameInput> inputs = default, ReadOnlySpan<HitRequest> hits = default, Rewind rewind = default)
    {
        if (inputs.Length > _units.Count) throw new ArgumentException("Unknown input slot", nameof(inputs));
        _events.Clear();
        _hitDetails.Clear();
        if (Phase == BattlePhase.Finished) return;
        Tick++;
        _rewind = rewind;
        if (Phase != BattlePhase.Active)
        {
            AdvancePause(inputs);
            RememberPositions();
            return;
        }
        if (Doubles) inputs = ResolveControllers(inputs);
        ActiveTicks++;
        foreach (var side in _sides.Values) side.AdvanceGuards();
        foreach (var u in _units) if (u.HelpingTicks > 0) u.HelpingTicks--;
        // Resolve both players' forms before calculating movement, weather bonuses or casts.
        for (int i = 0; i < inputs.Length; i++)
            if (inputs[i].GimmickTrigger != Gimmick.None) ActivateGimmick(i, inputs[i]);
        foreach (var hook in _hooks) hook.OnTick(this);
        for (int i = 0; i < _units.Count; i++)
        {
            var input = i < inputs.Length ? inputs[i] : default;
            if (_teams.Length > 0)
            {
                var previous = _units[i];
                input = SwitchInput(i, TrainerInput(i, input));
                // A deferred pivot already advanced the reserve's cooldowns this frame.
                if (previous != _units[i]) continue;
            }
            var unit = _units[i];
            if (unit.Hp == 0) continue;
            unit.EffectiveSpeed = SpeedFor(unit);
            unit.SolarCharge = Weather is Weather.Sun or Weather.HarshSun;
            input = ConditionInput(i, input);
            if (input.Skill is int index && (uint)index < unit.Skills.Moves.Count && unit.Skills.Moves[index].Id == "fakeout" && ActiveTicks - unit.EnteredAt > 5 * TickRate) input = input with { Skill = null };
            unit.Skills.Prepare(unit, input);
            unit.Advance(input, _arena);
            if (unit.Skills.StunTicks > 0) unit.Skills.StunTicks--;
            if (_teams.Length > 0) AdvanceSwitch(i);
        }
        AdvanceSkills(inputs);
        foreach (var hit in hits) Resolve(hit);
        FinishEnvironment();
        FinishTrainerItems();
        for (int i = 0; i < _units.Count; i++)
        {
            var unit = _units[i];
            if (!unit.IsDynamaxed) continue;
            unit.TickMax();
            if (!unit.IsDynamaxed) _events.Add(new(i, unit.Build.Species.Id, "max_end", new(unit.Position.X, unit.Position.Z)));
        }
        CheckFaints();
        RememberPositions();
    }

    private int NextRandom(uint exclusiveMax)
    {
        _seed = unchecked(1664525u * _seed + 1013904223u);
        return (int)(((ulong)_seed * exclusiveMax) >> 32);
    }
}
