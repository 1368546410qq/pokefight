using System.Text.Json;
using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

public sealed partial class BattleWorld
{
    private readonly List<int> _casting = [];

    private void AdvanceSkills(ReadOnlySpan<FrameInput> inputs)
    {
        _casting.Clear();
        for (int i = 0; i < _units.Count; i++)
            if (_units[i].Skills.Cast != null) _casting.Add(i);
        // Priority breaks simultaneous releases, then spawn order breaks ties.
        if (_casting.Count > 1) _casting.Sort((a, b) =>
        {
            int order = _units[b].Skills.Cast!.Move.Priority.CompareTo(_units[a].Skills.Cast!.Move.Priority);
            return order != 0 ? order : a.CompareTo(b);
        });
        foreach (int slot in _casting)
        {
            var unit = _units[slot];
            if (unit.Hp == 0 || unit.Skills.Cast is not { } cast) continue;
            var move = cast.Move;
            bool released = cast.Advance(slot < inputs.Length ? inputs[slot] : default);
            if (released || !cast.Released || unit.Skills.HighAir && cast.DiveTicks == 0)
            {
                var shape = move.Targeting;
                if (unit.Conditions.AimTicks > 0 && move.Base.Category != "Status" && shape.Mode is "line_skillshot" or "cone_sector" ||
                    move.Id is "thunder" or "hurricane" && Weather is Weather.Rain or Weather.HeavyRain ||
                    move.Id == "blizzard" && Weather == Weather.Snow)
                    shape = shape with { Mode = "auto_lock_range", AutoLock = true, ScatterRadius = 0 };
                if (move.Id == "hurricane" && Weather is Weather.Sun or Weather.HarshSun)
                    shape = shape with { Radius = shape.Radius * .5 };
                var bait = Redirect(unit, cast);
                cast.Wheel = Wheel(shape, unit.Position, bait == null ? cast.Aim : new(bait.Position.X, bait.Position.Z));
                if (shape.Mode is "line_skillshot" or "cone_sector" or "auto_lock_range") unit.Face(cast.Wheel);
            }
            if (released)
            {
                unit.Conditions.LastSlot = cast.Slot;
                if (move.Base.Category != "Status") unit.Conditions.AimTicks = 0;
                if (unit.Conditions.PowderTicks > 0 && move.Base.Type == "Fire")
                {
                    unit.Conditions.PowderTicks = 0;
                    unit.Skills.StartCooldown(cast);
                    unit.Skills.Cast = null;
                    Residual(slot, "powder", unit.MaxHp / 4);
                    continue;
                }
                if (move.ZPowered) ReleaseZ(slot, unit, cast);
                if (!unit.IsDynamaxed && !SuppressItem(unit) && unit.Build.Item is "choiceband" or "choicespecs" or "choicescarf") unit.ChoiceSlot ??= cast.Slot;
                if (unit.Build.Ability is "protean" or "libero" && unit.Build.SingleType == null)
                    unit.Build = unit.Build with { ChangedType = move.Base.Type };
            }
            if (released && move.Realtime.Archetype != "counter_stance")
            {
                double factor = HasPressure(unit, cast) ? 1.4 : 1;
                if (Side(unit.Team).Tailwind > 0 && move.Priority == 0) factor *= .9;
                unit.Skills.StartCooldown(cast, factor);
            }
            if (cast.DiveTicks > 0) Descend(unit, cast);
            while (unit.Skills.Cast == cast && cast.TryNext(out var step)) Execute(slot, unit, cast, step);
        }
        AdvanceEffects();
    }

    private CastWheel Wheel(TargetingDef shape, Position origin, AimPoint aim)
    {
        var wheel = new CastWheel(shape, origin, aim);
        if (shape.Mode != "ground_circle") return wheel;
        var center = wheel.Center;
        return new(shape, origin, new(_arena.Clamp(center.X), _arena.Clamp(center.Z)));
    }

    private bool HasPressure(PokemonEntity source, MoveTimeline cast)
    {
        if (cast.Wheel.Shape.Mode == "self_instant") return false;
        bool Pressures(PokemonEntity t) => t.Team != source.Team && t.Build.Ability == "pressure" &&
            CastWheel.Distance(t.Position, source.Position) <= 14000;
        if (cast.Move.Realtime.Doubles.TargetScope == "single_enemy")
            return SelectTarget(source, cast) is { } target && Pressures(target);
        return Candidates(source, cast).Any(Pressures);
    }

    private void Execute(int slot, PokemonEntity unit, MoveTimeline cast, JsonElement step)
    {
        string action = step.GetProperty("action").GetString()!;
        var state = unit.Skills;
        var wheel = cast.Wheel;
        switch (action)
        {
            case "counter":
                state.ExpiredCounter = null;
                state.CounterRule = step;
                state.CounterTicks = MoveTimeline.Ticks(step.GetProperty("durationSec").GetDouble());
                break;
            case "guard":
                state.Guard(cast, step);
                break;
            case "launch":
                if (SelectTarget(unit, cast) is { } target)
                    _shots.Add(new(slot, unit, target, cast, unit.Position, step.GetProperty("speed").GetDouble() * 1000 / TickRate));
                break;
            case "warn":
                if (wheel.Shape.AutoLock) cast.LockedTarget = SelectTarget(unit, cast);
                else
                {
                    var shape = wheel.Shape;
                    if (Weather is Weather.Sun or Weather.HarshSun)
                    {
                        cast.Delay = MoveTimeline.Ticks(step.GetProperty("sunExtraSec").GetDouble());
                        shape = shape with { Radius = shape.Radius * step.GetProperty("sunRadiusScale").GetDouble() };
                    }
                    double angle = NextRandom(360) * Math.PI / 180;
                    double offset = NextRandom(1001) * shape.ScatterRadius;
                    cast.Wheel = Wheel(shape, wheel.Origin, new(wheel.Center.X + (int)(offset * Math.Cos(angle)),
                        wheel.Center.Z + (int)(offset * Math.Sin(angle))));
                }
                break;
            case "spawn_hitbox":
                _waves.Add(new(slot, unit, cast, step.GetProperty("expandSpeed").GetDouble() * 1000 / TickRate));
                break;
            case "dash":
                var victim = SelectTarget(unit, cast);
                var point = wheel.Along(victim == null ? wheel.Range : wheel.Forward(ContactPoint(unit, victim, cast)));
                unit.Dash(_arena, point);
                if (victim != null && unit.Position.X == point.X && unit.Position.Z == point.Z)
                    Strike(slot, victim, cast);
                break;
            case "restore":
                RestoreHealth(unit, cast.Move.Id, step.GetProperty("fraction").GetDouble());
                break;
            case "vanish":
                state.Vanished = true;
                state.Burrowed = cast.Move.Id == "dig";
                break;
            case "takeoff":
                unit.Place(_arena, new(unit.Position.X, unit.Position.Z),
                    (int)(step.GetProperty("height").GetDouble() * 1000));
                break;
            case "dive":
                cast.DiveTicks = MoveTimeline.Ticks(cast.Move.Realtime.Timeline.First(s =>
                    s.GetProperty("action").GetString() == "land").GetProperty("atSec").GetDouble() - step.GetProperty("atSec").GetDouble());
                break;
            case "land":
                state.Vanished = state.Burrowed = false;
                unit.Place(_arena, wheel.Center);
                goto case "apply_damage";
            case "apply_damage":
                if (cast.Move.Realtime.Archetype == "melee_strike" && !state.HighAir && !state.Vanished && !state.Diving)
                {
                    ApplyMeleeLunge(slot, unit, cast);
                    wheel = cast.Wheel;
                }
                if (cast.Move.Realtime.Doubles.TargetScope is "all_adjacent" or "all_enemies")
                {
                    var targets = Candidates(unit, cast).ToArray();
                    int count = SpreadCount(unit, cast, targets);
                    foreach (var other in targets) Strike(slot, other, cast, count);
                }
                else if (SelectTarget(unit, cast) is { } selected) Strike(slot, selected, cast);
                break;
            case "apply_field":
                ApplyField(unit, cast.Move.Id);
                if (cast.Move.Id == "chillyreception") Pivot(slot, cast.Move.Id);
                break;
            case "apply_status" when SupportMove(unit, cast):
                break;
            case "apply_status" when cast.Move.Id is "rest" or "sleeptalk":
                SleepMove(unit, cast);
                break;
            case "apply_status" when cast.Move.Id == "maxguard":
                state.MaxGuard = true;
                state.ShieldTicks = TickRate;
                break;
            case "apply_status" when cast.Move.Id == "bellydrum":
                if (unit.Hp > unit.MaxHp / 2 && unit.Build.Stages.Atk < 6)
                {
                    unit.TakeDamage(unit.MaxHp / 2);
                    unit.Build = unit.Build with { Stages = unit.Build.Stages with { Atk = 6 } };
                    CheckHeld(unit);
                }
                break;
            case "apply_status" when cast.Move.Base.Target == "self" && cast.Move.Base.Effects.TryGetProperty("boosts", out _):
                var thief = _units.FirstOrDefault(t => t.Team != unit.Team && t.Hp > 0 && t.Conditions.Snatch > 0);
                if (thief != null) thief.Conditions.Snatch = 0;
                ApplyBoosts(thief ?? unit, cast.Move.Base.Effects.GetProperty("boosts"));
                break;
            case "apply_status" when cast.Move.Id == "substitute":
                int cost = unit.MaxHp / 4;
                if (unit.Hp > cost && unit.SubstituteHp == 0)
                {
                    unit.TakeDamage(cost);
                    CheckHeld(unit);
                    unit.SubstituteHp = cost;
                }
                break;
            case "apply_status" when cast.Move.Id == "batonpass":
                Pivot(slot, cast.Move.Id);
                break;
            case "apply_status" when cast.Move.Id == "helpinghand":
                var ally = _units.FirstOrDefault(t => t != unit && t.Team == unit.Team && t.Hp > 0);
                if (ally != null) { ally.HelpingTicks = 4 * TickRate; cast.LockedTarget = ally; }
                break;
            case "apply_status" when cast.Move.Id is "followme" or "ragepowder":
                state.Powder = cast.Move.Id == "ragepowder";
                state.FollowMeTicks = 3 * TickRate;
                break;
            case "apply_status":
                if (cast.Move.Realtime.Doubles.TargetScope is "all_enemies" or "all_adjacent")
                {
                    foreach (var other in Candidates(unit, cast).ToArray()) Strike(slot, other, cast);
                }
                else if (wheel.Shape.Mode != "self_instant" && SelectTarget(unit, cast) is { } foe) Strike(slot, foe, cast);
                break;
            case "end_recovery":
                state.Cast = null;
                break;
        }
        if (action == "apply_damage" && cast.Move.Id is "selfdestruct" or "explosion" or "mistyexplosion") unit.TakeDamage(unit.Hp);
        var mark = cast.LockedTarget?.Position;
        _events.Add(new(slot, cast.Move.Id, action, mark is { } p ? new(p.X, p.Z) : cast.Wheel.Center));
    }

    private void ApplyMeleeLunge(int slot, PokemonEntity unit, MoveTimeline cast)
    {
        var wheel = cast.Wheel;
        double lungeMm = cast.Move.Priority > 0 ? 2800 : cast.Move.Base.BasePower >= 120 ? 2000 : 2400;
        double clear = _arena.ClearRange(wheel.Origin, wheel.X, wheel.Z, wheel.Range + lungeMm);
        double maxForward = Math.Min(wheel.Range + lungeMm, clear);
        double coneBase = Math.Max(wheel.Shape.Radius * 1000, 1400);
        PokemonEntity? target = null;
        double bestForward = double.MaxValue;
        foreach (var other in _units)
        {
            if (other == unit || other.Team == unit.Team || other.Hp == 0 || !ContactAllowed(unit, other, cast)) continue;
            var p = ContactPoint(unit, other, cast);
            double forward = wheel.Forward(p);
            if (forward < 0 || forward > maxForward) continue;
            double dx = p.X - wheel.Origin.X, dz = p.Z - wheel.Origin.Z;
            double lateral = Math.Abs(dx * wheel.Z - dz * wheel.X);
            if (lateral > coneBase + forward * 0.45 + ExtraRadius(unit, other, cast)) continue;
            if (forward < bestForward) { bestForward = forward; target = other; }
        }
        double stepDist;
        if (target != null)
        {
            double stopGap = unit.Radius + target.Radius + 120;
            stepDist = Math.Clamp(bestForward - stopGap, 0, lungeMm);
        }
        else stepDist = lungeMm * 0.6;
        if (stepDist <= 50) return;
        var origin = unit.Position;
        unit.Dash(_arena, wheel.Along(stepDist));
        if (unit.Position.X == origin.X && unit.Position.Z == origin.Z) return;
        cast.Wheel = Wheel(wheel.Shape, unit.Position, new(unit.Position.X + (int)(wheel.X * 10000), unit.Position.Z + (int)(wheel.Z * 10000)));
        _events.Add(new(slot, cast.Move.Id, "lunge", new(origin.X, origin.Z)));
    }

    private void Descend(PokemonEntity unit, MoveTimeline cast)
    {
        var end = cast.Wheel.Center;
        int remaining = --cast.DiveTicks;
        if (remaining == 0) return;
        var p = unit.Position;
        unit.Place(_arena, new(p.X + (end.X - p.X) / (remaining + 1), p.Z + (end.Z - p.Z) / (remaining + 1)),
            Math.Max(1, p.Y - p.Y / (remaining + 1)));
    }
}
