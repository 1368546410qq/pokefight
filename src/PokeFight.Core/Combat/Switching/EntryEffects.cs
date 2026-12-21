using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

public sealed partial class BattleWorld
{
    internal void ApplyEntry(PokemonEntity unit)
    {
        var b = unit.Build;
        int hp = unit.Hp;
        _teams[unit.Team].Hazards.Apply(unit, _formula, Terrain);
        if (unit.Hp < hp) _events.Add(new(unit.Team, "hazards", "hazard", new(unit.Position.X, unit.Position.Z), unit.Team, hp - unit.Hp));
        if (unit.Hp == 0) return;
        var enemy = _units[1 - unit.Team];
        var foe = enemy.Build;
        if (b.Ability == "intimidate" && foe.Item != "clearamulet" && foe.Ability is not
           ("clearbody" or "innerfocus" or "scrappy" or "oblivious" or "owntempo" or "hypercutter" or "whitesmoke"))
            enemy.Build = foe with { Stages = foe.Stages with { Atk = Math.Max(-6, foe.Stages.Atk - 1) } };
        Weather = b.Ability switch
        {
            "drizzle" => Weather.Rain,
            "drought" => Weather.Sun,
            "sandstream" => Weather.Sandstorm,
            "snowwarning" => Weather.Snow,
            _ => Weather
        };
    }
    private void StatusMove(int side, PokemonEntity target, string id)
    {
        var b = target.Build;
        if (id == "partingshot")
        {
            var stages = b.Stages with { Atk = Math.Max(-6, b.Stages.Atk - 1), Spa = Math.Max(-6, b.Stages.Spa - 1) };
            if (stages == b.Stages || b.Ability == "clearbody" || b.Item == "clearamulet") return;
            target.Build = b with { Stages = stages };
            Pivot(side, id);
        }
        else if (id == "defog")
        {
            foreach (var team in _teams) team.Hazards.Clear();
            Terrain = Terrain.None;
            target.Build = b with { Stages = b.Stages with { Evasion = Math.Max(-6, b.Stages.Evasion - 1) } };
        }
    }
}
