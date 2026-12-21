using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

public sealed partial class BattleWorld
{
    private void Resolve(HitRequest request)
    {
        var source = _units[request.Source];
        var target = _units[request.Target];
        var move = _data.Moves[request.MoveId];
        if (source.Hp == 0 || !target.Reachable(move) || target.IsInvulnerable) return;
        var hit = new HitEvent(request, move, request.Context ?? new(Weather: Weather, Terrain: Terrain));
        foreach (var hook in _hooks)
        {
            hook.OnBeforeHit(this, hit);
            if (hit.Cancelled) return;
        }
        if (move.Base.Category == "Status")
        {
            StatusMove(request.Source, target, move.Id);
            return;
        }
        var context = hit.Context;
        string? state = target.Skills.HighAir ? "high_air" : target.Skills.Burrowed ? "burrowed" : null;
        double multiplier = state == "high_air" && move.Id is "hurricane" or "smackdown" ? 2 : 1;
        foreach (var bonus in move.Realtime.Verticality.BonusAgainstStates)
            if (bonus.GetProperty("state").GetString() == state) multiplier = bonus.GetProperty("damageMultiplier").GetDouble();
        if (target.Skills.Cast is { Released: false } charging &&
            charging.Move.Realtime.ChargeRule.Interruptible == "super_armor") multiplier *= .75;
        hit.Damage = _formula.Calculate(source.Build, target.Build, move, context with
        {
            Critical = context.Critical ?? NextRandom(24) == 0,
            Roll = context.Roll ?? 85 + NextRandom(16),
            SourceAirborne = source.IsAirborne,
            TargetAirborne = target.IsAirborne,
            FinalModifier4096 = (int)Math.Min(65535, context.FinalModifier4096 * multiplier)
        });
        if (hit.Damage <= 0) return;
        if (target.SubstituteHp > 0)
        {
            target.SubstituteHp = Math.Max(0, target.SubstituteHp - hit.Damage);
            if (move.Id is "uturn" or "voltswitch" or "flipturn") Pivot(request.Source, move.Id);
            return;
        }
        target.TakeDamage(hit.Damage);
        if (target.Skills.HighAir)
        {
            target.Place(_arena, new(target.Position.X, target.Position.Z));
            target.Skills.Cast = null;
        }
        if (target.Skills.Cast is { Released: false } cast && cast.Move.Realtime.ChargeRule.Interruptible == "cancel_on_hit")
            Interrupt(request.Target);
        if (move.Id is "thunderbolt" or "thunder" && target.Hp > 0 && !target.Build.HasType("Electric") &&
            target.Poison == Switching.PoisonKind.None && !target.Build.Paralyzed && !target.Build.Burned && !(context.Terrain == Terrain.Misty && !target.IsAirborne) &&
            NextRandom(100) < move.Base.Effects.GetProperty("secondaries")[0].GetProperty("chance").GetInt32())
            target.Build = target.Build with { Paralyzed = true };
        _events.Add(new(request.Source, move.Id, "hit", new(target.Position.X, target.Position.Z), request.Target, hit.Damage));
        foreach (var hook in _hooks) hook.OnAfterHit(this, hit);
    }

    public void Interrupt(int slot)
    {
        var state = _units[slot].Skills;
        if (state.Cast is { Released: false } cast && cast.Move.Realtime.ChargeRule.Interruptible != "super_armor")
            state.Cast = null;
    }

    internal void Counter(HitRequest incoming, DamageContext context)
    {
        var attacker = _units[incoming.Source];
        var unit = _units[incoming.Target];
        var rule = unit.Skills.CounterRule;
        unit.Skills.EndCounter();
        unit.GrantImmunity(MoveTimeline.Ticks(rule.GetProperty("invulnerableSec").GetDouble()));
        // Prefer the back, then test adjacent directions if a wall or another unit occupies it.
        double angle = Math.Atan2(-attacker.Facing.Z, -attacker.Facing.X);
        double distance = rule.GetProperty("behind").GetDouble() * 1000;
        foreach (int offset in new[] { 0, 1, -1, 2, -2, 3, -3, 4 })
        {
            double a = angle + offset * Math.PI / 4;
            int x = attacker.Position.X + (int)Math.Round(distance * Math.Cos(a));
            int z = attacker.Position.Z + (int)Math.Round(distance * Math.Sin(a));
            if (_arena.Clamp(x) != x || _arena.Clamp(z) != z || _arena.Floor(x, z) > 0 ||
                _units.Any(u => u != unit && u.Hp > 0 && CastWheel.Distance(u.Position, new(x, 0, z)) < 2 * Arena.Radius)) continue;
            unit.Place(_arena, new(x, z));
            break;
        }
        _events.Add(new(incoming.Target, "suckerpunch", "blink", new(unit.Position.X, unit.Position.Z), incoming.Source));
        Resolve(new(incoming.Target, incoming.Source, "suckerpunch", new(Weather: context.Weather, Terrain: context.Terrain)));
    }

    public void PreselectPivot(int slot, Combatant reserve, params string[] moves)
    {
        if (_teams.Length > 0) throw new InvalidOperationException("Use FrameInput.PivotTo for team battles.");
        var unit = _units[slot];
        unit.Skills.Reserve = new(reserve, _arena, 0, 0, _durabilityPercent, unit.Team,
            moves.Select(id => _data.Moves[id]).ToArray());
        if (unit.Skills.PivotTicks > 0) Pivot(slot);
    }

    internal void Pivot(int slot, string move = "uturn")
    {
        if (_teams.Length > 0) { TeamPivot(slot, move); return; }
        var unit = _units[slot];
        if (unit.Skills.Reserve is not { Hp: > 0 } next)
        {
            unit.Skills.PivotTicks = TickRate;
            return;
        }
        var point = new AimPoint(unit.Position.X, unit.Position.Z);
        unit.LeaveField();
        next.Place(_arena, point);
        next.GrantImmunity(12);
        next.Skills.Reserve = unit;
        _units[slot] = next;
        _events.Add(new(slot, move, "switch", point));
        foreach (var hook in _hooks) hook.OnSwitchIn(this, next);
    }
}
