using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

public sealed partial class BattleWorld
{
    internal void ApplyEntry(PokemonEntity unit)
    {
        if (Side(unit.Team).HealReplacement)
        {
            unit.Heal(unit.MaxHp);
            Side(unit.Team).HealReplacement = false;
        }
        int hp = unit.Hp;
        if (_teams.Length != 0) _teams[unit.Team].Hazards.Apply(unit, _formula, Terrain, Weather);
        if (unit.Hp < hp) { int slot = _units.IndexOf(unit); _events.Add(new(slot, "hazards", "hazard", new(unit.Position.X, unit.Position.Z), slot, hp - unit.Hp)); }
        if (unit.Hp == 0) return;
        CheckHeld(unit);
        ApplyEntryAbility(unit);
    }
    private void ApplyEntryAbility(PokemonEntity unit)
    {
        ApplyField(unit, unit.Build.Ability);
        if (unit.Build.Ability != "intimidate") return;
        foreach (var enemy in _units)
        {
            var foe = enemy.Build;
            if (enemy.Team == unit.Team || foe.Item == "clearamulet" || foe.Ability is
                "clearbody" or "innerfocus" or "scrappy" or "oblivious" or "owntempo" or "hypercutter" or "whitesmoke") continue;
            enemy.Build = foe with { Stages = foe.Stages with { Atk = Math.Max(-6, foe.Stages.Atk - 1) } };
            CheckHeld(enemy);
        }
    }
    private void StatusMove(int side, PokemonEntity target, string id)
    {
        var b = target.Build;
        if (id == "partingshot")
        {
            var stages = b.Stages with { Atk = Math.Max(-6, b.Stages.Atk - 1), Spa = Math.Max(-6, b.Stages.Spa - 1) };
            if (stages == b.Stages || b.Ability == "clearbody" || b.Item == "clearamulet") return;
            target.Build = b with { Stages = stages };
            CheckHeld(target);
            Pivot(side, id);
        }
        else if (id == "defog")
        {
            foreach (var team in _teams) team.Hazards.Clear();
            Side(target.Team).ClearScreens();
            Terrain = Terrain.None;
            target.Build = b with { Stages = b.Stages with { Evasion = Math.Max(-6, b.Stages.Evasion - 1) } };
        }
    }
}
