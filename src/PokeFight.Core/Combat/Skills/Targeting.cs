using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Data;

namespace PokeFight.Core.Combat;

public sealed partial class BattleWorld
{
    private IEnumerable<PokemonEntity> Candidates(PokemonEntity source, MoveTimeline cast)
    {
        foreach (var other in _units)
            if (source != other && (source.Team != other.Team || cast.Move.Realtime.Doubles.FriendlyFire) &&
                other.Reachable(cast.Move) && cast.Wheel.Contains(other.Position,
                    source.Build.Stages.AimScaleAgainst(other.Build.Stages))) yield return other;
    }

    private PokemonEntity? SelectTarget(PokemonEntity source, MoveTimeline cast)
    {
        var wheel = cast.Wheel;
        var move = cast.Move;
        if (move.Base.Type is "Electric" or "Water" && move.Realtime.Doubles.TargetScope == "single_enemy" &&
            source.Build.Ability is not ("moldbreaker" or "teravolt" or "turboblaze"))
        {
            var rod = _units.Where(u => u != source && u.Build.Ability == (move.Base.Type == "Electric" ? "lightningrod" : "stormdrain") && u.Reachable(move) &&
                CastWheel.Distance(source.Position, u.Position) <= Math.Min(10000, wheel.Range))
                .MinBy(u => CastWheel.Distance(source.Position, u.Position));
            if (rod != null) return rod;
        }
        if (move.Id == "thunder" && wheel.Shape.AutoLock && cast.Released && cast.Elapsed > cast.ChargeTicks)
            return cast.LockedTarget;
        var targets = Candidates(source, cast);
        if (wheel.Shape.AutoLock)
        {
            // Stable ordering keeps spawn order for exact ties.
            return targets.OrderByDescending(u => u.Skills.FollowMeTicks > 0)
                .ThenByDescending(u => wheel.Forward(u.Position) / Math.Max(1, CastWheel.Distance(wheel.Origin, u.Position)))
                .ThenBy(u => CastWheel.Distance(wheel.Origin, u.Position)).FirstOrDefault();
        }
        if (wheel.Shape.Mode == "ground_circle")
            return targets.MinBy(u => CastWheel.Distance(u.Position, new(wheel.Center.X, 0, wheel.Center.Z)));
        return targets.MinBy(u => wheel.Forward(u.Position));
    }

    private void Strike(int slot, PokemonEntity target, CompiledMoveDef move, int count = 1)
    {
        int index = _units.IndexOf(target);
        if (index >= 0) Resolve(new(slot, index, move.Id, new(TargetsHit: count, Terrain: Terrain, Weather: Weather)));
    }

    private sealed class Shot(int slot, PokemonEntity source, PokemonEntity target, CompiledMoveDef move,
        Position start, double speed)
    {
        public Position Position = start;
        public void Retarget(PokemonEntity outgoing, PokemonEntity incoming)
        {
            if (target == outgoing) target = incoming;
        }
        public bool Advance(BattleWorld world)
        {
            if (world._units[slot] != source || !world._units.Contains(target) || !target.Reachable(move)) return true;
            var p = target.Position;
            double d = CastWheel.Distance(Position, p);
            if (d <= speed)
            {
                world.Strike(slot, target, move);
                return true;
            }
            Position = new(Position.X + (int)Math.Round((p.X - Position.X) * speed / d), 0,
                Position.Z + (int)Math.Round((p.Z - Position.Z) * speed / d));
            world._events.Add(new(slot, move.Id, "projectile", new(Position.X, Position.Z)));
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
                if (unit == source || _passed.Contains(unit) || CastWheel.Distance(wheel.Origin, unit.Position) > radius) continue;
                _passed.Add(unit);
                if (!unit.Reachable(cast.Move) || unit.IsInvulnerable || unit.Skills.ShieldTicks > 0 ||
                    !wheel.Contains(unit.Position, source.Build.Stages.AimScaleAgainst(unit.Build.Stages))) continue;
                // Lock the spread modifier at first contact for the entire expanding wave.
                if (_spread == 0) _spread = Math.Max(1, world.Candidates(source, cast)
                    .Count(t => !t.IsInvulnerable && t.Skills.ShieldTicks == 0));
                world.Strike(slot, unit, cast.Move, _spread);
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
