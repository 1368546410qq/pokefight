using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

public sealed partial class BattleWorld
{
    // Indirect attacks use their own targeting and damage, but share the caller's windup and cooldown.
    // Restrict the pool to direct attacks. Never recursively call another status or transformation.
    private CompiledMoveDef[]? _randomAttacks;
    private static bool Callable(CompiledMoveDef move) => move.Base.Category != "Status" &&
        move.Base.BasePower > 0 && !move.ZPowered &&
        move.Base.Effects.GetProperty("isMax").ValueKind == System.Text.Json.JsonValueKind.False &&
        move.Base.Effects.GetProperty("isZ").ValueKind == System.Text.Json.JsonValueKind.False &&
        move.Realtime.Timeline.Any(s => s.GetProperty("action").GetString() == "apply_damage") &&
        move.Id is not ("explosion" or "selfdestruct" or "mistyexplosion" or "snore" or "fakeout" or
            "dreameater" or "futuresight" or "doomdesire" or "thunder" or "voltswitch" or "flipturn");

    private void CallAttack(PokemonEntity unit, MoveTimeline caller)
    {
        int slot = _units.IndexOf(unit);
        var opponent = _units.Where(u => u.Team != unit.Team && u.Hp > 0)
            .MinBy(u => CastWheel.Distance(u.Position, unit.Position));
        if (opponent == null) return;
        CompiledMoveDef? move;
        switch (caller.Move.Id)
        {
            case "naturepower":
                move = _data.Moves[Terrain switch
                {
                    Terrain.Electric => "thunderbolt", Terrain.Psychic => "psychic",
                    Terrain.Grassy => "energyball", Terrain.Misty => "moonblast", _ => "triattack"
                }];
                break;
            case "metronome":
                _randomAttacks ??= _data.Moves.Values.Where(Callable).OrderBy(m => m.Id, StringComparer.Ordinal).ToArray();
                if (_randomAttacks.Length == 0) return;
                move = _randomAttacks[NextRandom((uint)_randomAttacks.Length)];
                break;
            case "assist":
                if (_teams.Length == 0) return;
                var pool = _teams[slot].Members.Skip(1).SelectMany(u => u.Skills.OriginalMoves).Where(Callable).ToArray();
                if (pool.Length == 0) return;
                move = pool[NextRandom((uint)pool.Length)];
                break;
            default:
                int previous = opponent.Conditions.LastSlot;
                move = opponent.Skills.Cast?.Move ?? (previous >= 0 ? opponent.Skills.Moves[previous] : null);
                if (move == null || !Callable(move)) return;
                break;
        }
        var aim = caller.Aim;
        var attack = new MoveTimeline(unit, caller.Slot, new(Aim: aim), move)
        {
            Wheel = Wheel(move.Targeting, unit.Position, aim)
        };
        Execute(slot, unit, attack, move.Realtime.Timeline.First(s => s.GetProperty("action").GetString() == "apply_damage"));
    }
}
