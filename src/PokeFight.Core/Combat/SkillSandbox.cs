using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

// Only owns newly created one-on-one worlds. No training flags in FrameInput or match rules.
public sealed class SkillSandbox
{
    public BattleWorld World { get; }
    public bool FreeCooldowns { get; private set; }

    public SkillSandbox(DataRegistry data, ArenaId arena, string player, string target, string[] moves, string response, string heldItem = "")
    {
        if (heldItem != "" && !data.Items.ContainsKey(heldItem)) throw new ArgumentException("Invalid item", nameof(heldItem));
        TeamMember Member(string id, string item, params string[] slots)
        {
            foreach (string move in slots) MoveDiagnostics.ValidateForBattle(data.Moves[move].Realtime);
            return new(new Combatant(data.Species[id], data.Natures["hardy"]) { Item = item }, slots);
        }

        World = BattleWorld.Practice(data, arena, Member(player, heldItem, moves), Member(target, "", response));
        SetFreeCooldowns(true);
    }

    public void SetFreeCooldowns(bool enabled)
    {
        FreeCooldowns = enabled;
        if (enabled) foreach (var u in World.Units) u.Skills.ClearCooldowns();
    }

    public void Step(FrameInput player = default, bool respond = false)
    {
        var p = World.Units[0].Position;
        World.Step([player, respond ? new(Skill: 0, Aim: new(p.X, p.Z)) : default]);
        if (FreeCooldowns) foreach (var u in World.Units) u.Skills.ClearCooldowns();
    }
}

public sealed partial class BattleWorld
{
    internal static BattleWorld Practice(DataRegistry data, ArenaId map, TeamMember player, TeamMember target)
    {
        var world = new BattleWorld(data, ArenaMaps.Get(map), trainerItemsEnabled: false) { TeamSize = 1 };
        SwitchManager Team(TeamMember member, int side) => new([new PokemonEntity(member.Build, world._arena,
            side == 0 ? -3000 : 3000, 0, world._durabilityPercent, side,
            member.Moves.Select(id => data.Moves[id]).ToArray())]);
        world._teams = [Team(player, 0), Team(target, 1)];
        world.StartTeams();
        return world;
    }
}
