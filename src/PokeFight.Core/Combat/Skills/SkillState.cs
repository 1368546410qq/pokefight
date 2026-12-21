using System.Text.Json;
using PokeFight.Core.Data;

namespace PokeFight.Core.Combat.Skills;

public sealed class SkillState
{
    public IReadOnlyList<CompiledMoveDef> Moves { get; }
    public MoveTimeline? Cast { get; internal set; }
    public int CounterTicks { get; internal set; }
    public int ShieldTicks { get; internal set; }
    public int StunTicks { get; internal set; }
    public int FollowMeTicks { get; set; }
    public bool HighAir { get; internal set; }
    public bool Burrowed { get; set; }
    public int PivotTicks { get; internal set; }
    internal JsonElement CounterRule { get; set; }
    internal PokemonEntity? Reserve { get; set; }
    private int _repeatWindow, _guardChain;
    private int[] _cooldowns;
    internal SkillState MovementCopy()
    {
        var copy = (SkillState)MemberwiseClone();
        copy._cooldowns = (int[])_cooldowns.Clone();
        copy.Cast = Cast?.MovementCopy();
        return copy;
    }
    public int Cooldown(int slot) => _cooldowns[slot];

    internal SkillState(CompiledMoveDef[] moves)
    {
        if (moves.Length > 4 || moves.Distinct().Count() != moves.Length)
            throw new ArgumentException("Expected up to four unique moves.", nameof(moves));
        Moves = Array.AsReadOnly(moves);
        _cooldowns = new int[moves.Length];
    }

    internal void StartCooldown(MoveTimeline cast, double factor = 1) =>
        _cooldowns[cast.Slot] = MoveTimeline.Ticks(cast.Move.CooldownSec * factor);

    internal void Guard(MoveTimeline cast, JsonElement step)
    {
        _guardChain = _repeatWindow > 0 ? Math.Min(3, _guardChain + 1) : 0;
        ShieldTicks = MoveTimeline.Ticks(step.GetProperty("durationSec").GetDouble()) >> _guardChain;
        StartCooldown(cast, 1 + .5 * _guardChain);
        _repeatWindow = Cooldown(cast.Slot) + MoveTimeline.Ticks(step.GetProperty("repeatWindowSec").GetDouble());
    }

    internal MoveTimeline? ExpiredCounter;
    internal void EndCounter(bool expired = false)
    {
        ExpiredCounter = expired ? Cast : null;
        StartCooldown(Cast!);
        CounterTicks = 0;
        Cast = null;
    }

    internal void ResetOnExit()
    {
        ExpiredCounter = null;
        if (CounterTicks > 0) EndCounter();
        Cast = null;
        Reserve = null;
        PivotTicks = ShieldTicks = FollowMeTicks = StunTicks = 0;
        HighAir = Burrowed = false;
    }

    internal void TickCooldowns()
    {
        for (int i = 0; i < Moves.Count; i++) if (_cooldowns[i] > 0) _cooldowns[i]--;
        if (_repeatWindow > 0) _repeatWindow--;
    }

    internal void Prepare(PokemonEntity unit, FrameInput input)
    {
        TickCooldowns();
        if (ShieldTicks > 0) ShieldTicks--;
        if (FollowMeTicks > 0) FollowMeTicks--;
        if (PivotTicks > 0) PivotTicks--;
        if (CounterTicks > 0 && --CounterTicks == 0) EndCounter(true);
        if (unit.Hp == 0 || unit.IsDodging || StunTicks > 0 || input.Skill is not int slot ||
            (uint)slot >= Moves.Count || Cooldown(slot) > 0) return;
        if (Cast != null && !(Moves[slot].Priority >= 4 && Cast.Released && CounterTicks == 0 &&
            !HighAir && Cast.Move.Base.BasePower <= 90 && Cast.Move.ChargeTimeSec <= .5)) return;
        Cast = new(unit, slot, input);
    }

    internal int MovementPercent => StunTicks > 0 || HighAir ? 0 :
        Cast == null || Cast.Released && CounterTicks == 0 ? 100 :
        Cast.Move.Realtime.ChargeRule.MoveMode switch { "locked" => 0, "slow_move" => 40, _ => 100 };

    internal bool CanDodge => StunTicks == 0 && (Cast == null || !Cast.Released &&
        Cast.Elapsed < Cast.ChargeTicks * Cast.Move.Realtime.ChargeRule.DodgeCancelBeforeRatio);
}
