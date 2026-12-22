using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Combat.Movement;

namespace PokeFight.Core.Combat;

public sealed partial class BattleWorld
{
    public double ClearRange(CastWheel wheel) => wheel.Shape.Mode == "line_skillshot"
        ? _arena.ClearRange(wheel.Origin, wheel.X, wheel.Z, wheel.Range) : wheel.Range;

    private bool BehindCover(PokemonEntity source, PokemonEntity other, MoveTimeline cast)
    {
        var wheel = cast.Wheel;
        if (wheel.Shape.Mode != "line_skillshot") return false;
        double clear = ClearRange(wheel);
        return clear < wheel.Range && wheel.Forward(ContactPoint(source, other, cast)) >= clear;
    }

    private IEnumerable<PokemonEntity> Candidates(PokemonEntity source, MoveTimeline cast)
    {
        foreach (var other in _units)
            if (source != other && (source.Team != other.Team || cast.Move.Realtime.Doubles.FriendlyFire) &&
                ContactAllowed(source, other, cast) && !BehindCover(source, other, cast) && cast.Wheel.Contains(ContactPoint(source, other, cast),
                    source.Build.Stages.AimScaleAgainst(other.Build.Stages), ExtraRadius(source, other, cast))) yield return other;
    }

    private PokemonEntity? Redirect(PokemonEntity source, MoveTimeline cast)
    {
        if (cast.Move.Realtime.Doubles.TargetScope != "single_enemy" && !(cast.Move.Realtime.Doubles.TargetScope == "all_enemies" && cast.Move.Targeting.Mode is "cone_sector" or "line_skillshot" or "ground_circle")) return null;
        var b = source.Build;
        return _units.Where(t => t.Team != source.Team && t.Skills.FollowMeTicks > 0 && t.Reachable(cast.Move) &&
            (!t.Skills.Powder || !(b.HasType("Grass") || b.Ability == "overcoat" || b.Item == "safetygoggles")) &&
            CastWheel.Distance(t.Position, source.Position) <= cast.Move.Targeting.Range * 1000).MaxBy(t => t.Skills.FollowMeTicks);
    }

    private int SpreadCount(PokemonEntity source, MoveTimeline cast, IEnumerable<PokemonEntity> candidates)
    {
        var move = Formulas.DamageFormula.ResolveMove(source.Build, cast.Move);
        return Math.Max(1, candidates.Count(t => !t.IsInvulnerable && t.Skills.ShieldTicks == 0 &&
            !(t.Team != source.Team && CounterAvailable(source, t)) && !GuardHook.TeamBlocks(Side(t.Team), move) && !AbilityHook.Absorbs(source, t, move.Base.Type) &&
            CanDamage(source, t, new(default, move, new(Terrain: Terrain, Weather: Weather)))));
    }

    private PokemonEntity? SelectTarget(PokemonEntity source, MoveTimeline cast)
    {
        var wheel = cast.Wheel;
        var move = Formulas.DamageFormula.ResolveMove(source.Build, cast.Move);
        if (cast.LastAttacker is { } attacker)
            return Candidates(source, cast).Contains(attacker) ? attacker : null;
        if (wheel.Shape.AutoLock && Redirect(source, cast) is { } forced) return forced;
        if (move.Base.Type is "Electric" or "Water" && move.Realtime.Doubles.TargetScope == "single_enemy" &&
            source.Build.Ability is not ("moldbreaker" or "teravolt" or "turboblaze"))
        {
            var rod = _units.Where(u => u != source && u.Build.Ability == (move.Base.Type == "Electric" ? "lightningrod" : "stormdrain") && u.Reachable(move) &&
                CastWheel.Distance(source.Position, u.Position) <= Math.Min(10000, wheel.Range))
                .MinBy(u => CastWheel.Distance(source.Position, u.Position));
            if (rod != null) return BehindCover(source, rod, cast) ? null : rod;
        }
        if (move.Id == "thunder" && wheel.Shape.AutoLock && cast.Released && cast.Elapsed > cast.ChargeTicks)
            return cast.LockedTarget;
        var targets = Candidates(source, cast);
        if (wheel.Shape.AutoLock)
        {
            // Stable ordering keeps spawn order for exact ties.
            return targets.OrderByDescending(u => wheel.Forward(u.Position) / Math.Max(1, CastWheel.Distance(wheel.Origin, u.Position)))
                .ThenBy(u => CastWheel.Distance(wheel.Origin, u.Position)).FirstOrDefault();
        }
        if (wheel.Shape.Mode == "ground_circle")
            return targets.MinBy(u => CastWheel.Distance(ContactPoint(source, u, cast), new(wheel.Center.X, 0, wheel.Center.Z)));
        return targets.MinBy(u => wheel.Forward(ContactPoint(source, u, cast)));
    }

    private void Strike(int slot, PokemonEntity target, MoveTimeline cast, int count = 1)
    {
        int index = _units.IndexOf(target);
        if (index >= 0) Resolve(new(slot, index, cast.Move.Id, new(TargetsHit: count, Terrain: Terrain, Weather: Weather)) { Cast = cast });
    }

    private sealed class Shot(int slot, PokemonEntity source, PokemonEntity target, MoveTimeline cast,
        Position start, double speed)
    {
        public Position Position = start;
        public void Retarget(PokemonEntity outgoing, PokemonEntity incoming)
        {
            if (target == outgoing) target = incoming;
        }
        public bool Advance(BattleWorld world)
        {
            if (world._units[slot] != source || !world._units.Contains(target) || !target.Reachable(cast.Move)) return true;
            var p = target.Position;
            double d = CastWheel.Distance(Position, p);
            if (d <= speed)
            {
                world.Strike(slot, target, cast);
                return true;
            }
            Position = new(Position.X + (int)Math.Round((p.X - Position.X) * speed / d), 0,
                Position.Z + (int)Math.Round((p.Z - Position.Z) * speed / d));
            world._events.Add(new(slot, cast.Move.Id, "projectile", new(Position.X, Position.Z)));
            return false;
        }
    }

    private sealed class Wave(int slot, PokemonEntity source, MoveTimeline cast, double speed)
    {
        private readonly HashSet<PokemonEntity> _passed = [];
        private int _age;
        private int _spread;
        public bool Advance(BattleWorld world)
        {
            if (world._units[slot] != source) return true;
            double radius = ++_age * speed;
            var wheel = cast.Wheel;
            foreach (var unit in world._units)
            {
                if (unit == source || _passed.Contains(unit) || CastWheel.Distance(wheel.Origin, world.ContactPoint(source, unit, cast)) > radius + world.ExtraRadius(source, unit, cast)) continue;
                _passed.Add(unit);
                if (!world.ContactAllowed(source, unit, cast) || GuardHook.TeamBlocks(world.Side(unit.Team), cast.Move) || unit.IsInvulnerable || unit.Skills.ShieldTicks > 0 ||
                    !wheel.Contains(world.ContactPoint(source, unit, cast), source.Build.Stages.AimScaleAgainst(unit.Build.Stages), world.ExtraRadius(source, unit, cast))) continue;
                // Lock the spread modifier at first contact for the entire expanding wave.
                if (_spread == 0) _spread = world.SpreadCount(source, cast, world.Candidates(source, cast).Where(t => t == unit || !_passed.Contains(t)));
                world.Strike(slot, unit, cast, _spread);
            }
            return radius >= wheel.Range;
        }
    }

    private readonly List<Shot> _shots = [];
    private readonly List<Wave> _waves = [];
    private void AdvanceEffects()
    {
        if (_shots.Count == 0 && _waves.Count == 0) return;
        _shots.RemoveAll(shot => shot.Advance(this));
        _waves.RemoveAll(wave => wave.Advance(this));
    }
}
