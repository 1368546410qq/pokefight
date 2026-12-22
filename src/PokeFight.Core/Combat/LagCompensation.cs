using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Combat.Skills;

namespace PokeFight.Core.Combat;

// Server chooses the one-way delay. Replays store this decision, never a client-supplied time.
public readonly record struct Rewind(byte Left, byte Right, byte LeftPartner = 0, byte RightPartner = 0)
{
    public const int Limit = 12;
    public static byte FromRtt(int milliseconds) => (byte)Math.Clamp((int)Math.Round(milliseconds * .03), 0, Limit);
    internal int For(int side) => side switch { 0 => Left, 1 => Right, 2 => LeftPartner, 3 => RightPartner, _ => 0 };
}

public sealed partial class BattleWorld
{
    private readonly record struct Sample(PokemonEntity Unit, int Deployment, Position Point, bool HighAir,
        bool Burrowed, bool Vanished, bool Diving, bool Airborne, bool Immune, int Radius, MoveTimeline? Counter);
    private readonly Sample[,] _history = new Sample[4, Rewind.Limit];
    private Rewind _rewind;

    private void RememberPositions()
    {
        for (int i = 0; i < Math.Min(4, _units.Count); i++)
        {
            var u = _units[i];
            _history[i, Tick % Rewind.Limit] = new(u, u.Deployment, u.Position, u.Skills.HighAir,
                u.Skills.Burrowed, u.Skills.Vanished, u.Skills.Diving, u.IsAirborne, u.IsInvulnerable, u.Radius, u.Skills.CounterTicks > 0 ? u.Skills.Cast : null);
        }
    }

    private Sample? Past(PokemonEntity source, PokemonEntity target)
    {
        int age = _rewind.For(Trainer(_units.IndexOf(source)));
        if (age is <= 0 or > Rewind.Limit || Tick <= age || _units.Count > 4) return null;
        var sample = _history[_units.IndexOf(target), (Tick - age) % Rewind.Limit];
        return sample.Unit == target && sample.Deployment == target.Deployment ? sample : null;
    }

    private Position ContactPoint(PokemonEntity source, PokemonEntity target, MoveTimeline cast) =>
        cast.Wheel.Shape.AutoLock ? target.Position : Past(source, target)?.Point ?? target.Position;

    private int ExtraRadius(PokemonEntity source, PokemonEntity target, MoveTimeline cast) =>
        (cast.Wheel.Shape.AutoLock ? target.Radius : Past(source, target)?.Radius ?? target.Radius) - Arena.Radius;

    private bool ContactAllowed(PokemonEntity source, PokemonEntity target, MoveTimeline cast)
    {
        if (!target.Reachable(cast.Move)) return false;
        if (cast.Wheel.Shape.AutoLock || Past(source, target) is not { } old) return true;
        return !old.Immune && target.LayerReachable(cast.Move, old.HighAir, old.Burrowed, old.Airborne, old.Vanished, old.Diving);
    }

    internal bool CounterAvailable(PokemonEntity attacker, PokemonEntity defender)
    {
        if (defender.Skills.CounterTicks > 0) return true;
        // Only a naturally expired stance can catch a late hit, once. Never revive a consumed stance.
        return Past(attacker, defender)?.Counter is { } stance && stance == defender.Skills.ExpiredCounter;
    }
}
