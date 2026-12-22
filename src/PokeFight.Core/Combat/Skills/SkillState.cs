using System.Text.Json;
using PokeFight.Core.Data;

namespace PokeFight.Core.Combat.Skills;

public sealed class SkillState
{
    public IReadOnlyList<CompiledMoveDef> Moves { get; private set; }
    public IReadOnlyList<CompiledMoveDef> OriginalMoves { get; }
    public bool MaxGuard { get; internal set; }
    private int[]? _originalCooldowns;
    internal void ReplaceMoves(CompiledMoveDef[] moves) => Moves = Array.AsReadOnly(moves);
    internal void RestoreMoves() => Moves = OriginalMoves;
    internal void StartMax(CompiledMoveDef[] moves)
    {
        ReplaceMoves(moves);
        _originalCooldowns = _cooldowns;
        _cooldowns = new int[moves.Length];
    }
    internal void EndMax()
    {
        RestoreMoves();
        _cooldowns = _originalCooldowns!;
        _originalCooldowns = null;
        Cast = null;
        if (MaxGuard) ShieldTicks = 0;
        MaxGuard = false;
    }
    public MoveTimeline? Cast
    {
        get;
        internal set
        {
            if (value == null) CounterTicks = 0;
            if (Vanished && field != value) Vanished = Burrowed = false;
            field = value;
        }
    }
    public int CounterTicks { get; internal set; }
    internal string ShieldMove = "";
    public int ShieldTicks { get; internal set; }
    public int StunTicks { get; internal set; }
    internal bool Powder { get; set; }
    public int FollowMeTicks { get; set; }
    public bool HighAir { get; internal set; }
    public bool Burrowed { get; set; }
    public bool Vanished { get; internal set; }
    public bool Diving => Vanished && Cast?.Move.Id == "dive";
    public int PivotTicks { get; internal set; }
    internal JsonElement CounterRule { get; set; }
    internal PokemonEntity? Reserve { get; set; }
    private int _repeatWindow, _guardChain;
    private int[] _cooldowns;
    internal SkillState MovementCopy()
    {
        var copy = (SkillState)MemberwiseClone();
        copy._cooldowns = (int[])_cooldowns.Clone();
        copy._originalCooldowns = (int[]?)_originalCooldowns?.Clone();
        copy.Cast = Cast?.MovementCopy();
        return copy;
    }
    public int Cooldown(int slot) => _cooldowns[slot];

    internal SkillState(CompiledMoveDef[] moves)
    {
        if (moves.Length > 4 || moves.Distinct().Count() != moves.Length)
            throw new ArgumentException("Expected up to four unique moves.", nameof(moves));
        OriginalMoves = Moves = Array.AsReadOnly(moves);
        _cooldowns = new int[moves.Length];
    }

    // G-Max Depletion delays the last slot by one normal recovery. Max slots share their timer.
    internal void DelaySlot(int slot)
    {
        int delay = MoveTimeline.Ticks(Moves[slot].CooldownSec);
        if (_originalCooldowns == null) _cooldowns[slot] += delay;
        else Array.Fill(_cooldowns, _cooldowns[slot] + delay);
    }

    internal void StartCooldown(MoveTimeline cast, double factor = 1)
    {
        if (_originalCooldowns != null) Array.Fill(_cooldowns, MoveTimeline.Ticks(cast.Move.CooldownSec));
        else _cooldowns[cast.Slot] = MoveTimeline.Ticks(OriginalMoves[cast.Slot].CooldownSec * factor);
    }

    internal void Guard(MoveTimeline cast, JsonElement step)
    {
        MaxGuard = false;
        ShieldMove = cast.Move.Id;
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
        Powder = false;
        PivotTicks = ShieldTicks = FollowMeTicks = StunTicks = 0;
        HighAir = Burrowed = Vanished = false;
    }

    internal void RefreshSlot(int slot)
    {
        if (_originalCooldowns == null && (uint)slot < _cooldowns.Length) _cooldowns[slot] = 0;
    }

    internal void ClearCooldowns() => Array.Clear(_cooldowns);

    internal void TickCooldowns()
    {
        for (int i = 0; i < Moves.Count; i++) if (_cooldowns[i] > 0) _cooldowns[i]--;
        if (_originalCooldowns != null)
            for (int i = 0; i < _originalCooldowns.Length; i++) if (_originalCooldowns[i] > 0) _originalCooldowns[i]--;
        if (_repeatWindow > 0) _repeatWindow--;
    }

    internal void Prepare(PokemonEntity unit, FrameInput input)
    {
        TickCooldowns();
        if (ShieldTicks > 0 && --ShieldTicks == 0) MaxGuard = false;
        if (FollowMeTicks > 0) FollowMeTicks--;
        if (PivotTicks > 0) PivotTicks--;
        if (CounterTicks > 0 && --CounterTicks == 0) EndCounter(true);
        if (unit.Hp == 0 || unit.IsDodging || StunTicks > 0 || input.Skill is not int slot ||
            (uint)slot >= Moves.Count || Cooldown(slot) > 0) return;
        if (!CanStart(slot)) return;
        Cast = new(unit, slot, input);
    }

    internal bool CanStart(int slot) => Cast == null || Moves[slot].Priority >= 4 && Cast.Released && CounterTicks == 0 &&
            !HighAir && !Vanished && Cast.Move.Base.BasePower <= 90 && Cast.Move.ChargeTimeSec <= .5;

    internal int MovementPercent => StunTicks > 0 || HighAir || Vanished ? 0 :
        Cast == null || Cast.Released && CounterTicks == 0 ? 100 :
        Cast.Move.Realtime.ChargeRule.MoveMode switch { "locked" => 0, "slow_move" => 40, _ => 100 };

    internal bool CanDodge => StunTicks == 0 && (Cast == null || !Cast.Released &&
        Cast.Elapsed < Cast.ChargeTicks * Cast.Move.Realtime.ChargeRule.DodgeCancelBeforeRatio);
}
