using PokeFight.Core.Data;
using PokeFight.Core.Formulas;
using Xunit;

namespace PokeFight.Tests;

internal static class BattleData
{
    internal static readonly DataRegistry Data = DataRegistry.Load(Path.Combine(AppContext.BaseDirectory, "data"));
    internal static Combatant Build(string id, string nature = "hardy") => new(Data.Species[id], Data.Natures[nature]);
}

public class FormulaTests
{
    private static readonly DataRegistry Data = BattleData.Data;
    private static readonly DamageFormula Formula = new(Data);
    private static Combatant Build(string id, string nature = "hardy") => BattleData.Build(id, nature);

    [Theory]
    [InlineData("Electric", "Water", "Ground", 0)]
    [InlineData("Grass", "Fire", "Flying", 0.25)]
    [InlineData("Fire", "Water", null, 0.5)]
    [InlineData("Water", "Rock", "Grass", 1)]
    [InlineData("Fire", "Steel", null, 2)]
    [InlineData("Ice", "Dragon", "Ground", 4)]
    public void TypeChartCombinesBothDefenses(string attack, string type, string? second, double expected) =>
        Assert.Equal(expected, Formula.Effectiveness(attack, type, second));

    [Fact]
    public void StabAccountsForOriginalTypeAdaptabilityAndTera()
    {
        var c = Build("charizard");
        Assert.Equal(1, DamageFormula.Stab(c, "Water"));
        Assert.Equal(1.5, DamageFormula.Stab(c, "Flying"));
        Assert.Equal(2, DamageFormula.Stab(c with { Ability = "adaptability" }, "Flying"));
        Assert.Equal(2, DamageFormula.Stab(c with { TeraType = "Fire" }, "Fire"));
        Assert.Equal(1.5, DamageFormula.Stab(c with { TeraType = "Water" }, "Flying"));
        Assert.Equal(1.5, DamageFormula.Stab(c with { TeraType = "Water" }, "Water"));
        Assert.Equal(2.25, DamageFormula.Stab(c with { TeraType = "Fire", Ability = "adaptability" }, "Fire"));
    }

    [Fact]
    public void StatsUseLevelIvsEvsAndAllNatures()
    {
        var species = Data.Species["charizard"];
        var neutral = Build("charizard");
        Assert.Equal(new BaseStats(153, 104, 98, 129, 105, 120), neutral.Stats);
        foreach (var nature in Data.Natures.Values)
        {
            var actual = new Combatant(species, nature).Stats;
            Assert.Equal(neutral.Stats.Hp, actual.Hp);
            void Check(string key, int value, int result) => Assert.Equal(
                value * (nature.Plus == key ? 110 : nature.Minus == key ? 90 : 100) / 100, result);
            Check("atk", 104, actual.Atk);
            Check("def", 98, actual.Def);
            Check("spa", 129, actual.Spa);
            Check("spd", 105, actual.Spd);
            Check("spe", 120, actual.Spe);
        }
        var trained = new Combatant(species, Data.Natures["timid"], 100,
            ivs: new(31, 0, 31, 31, 31, 31), evs: new(4, 0, 0, 252, 0, 252));
        Assert.Equal(new BaseStats(298, 155, 192, 317, 206, 328), trained.Stats);
        Assert.Equal(1, Build("shedinja").Stats.Hp);
        Assert.Throws<ArgumentOutOfRangeException>(() => new Combatant(species, Data.Natures["hardy"], 101));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Combatant(species, Data.Natures["hardy"], ivs: new(0, 0, -1, 0, 0, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Combatant(species, Data.Natures["hardy"], evs: new(8, 252, 252, 0, 0, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Combatant(species, Data.Natures["hardy"], evs: new(253, 0, 0, 0, 0, 0)));
    }

    [Fact]
    public void StagesClampAtSixAndAccuracyUsesThirds()
    {
        Assert.Equal(400, StatStages.Apply(100, 7));
        Assert.Equal(25, StatStages.Apply(100, -9));
        Assert.Equal(66, StatStages.Apply(100, -1));
        Assert.Equal(151, StatStages.Apply(101, 1));
        Assert.Equal(1d / 3, StatStages.AccuracyMultiplier(-6));
        Assert.Equal(3, StatStages.AccuracyMultiplier(6));
        Assert.Equal(1, new StatStages(Accuracy: 2).AimScaleAgainst(new(Evasion: 2)));
    }

    // pokemon-showdown 0.11.11, gen9customgame. Level 50, Hardy, 31 IVs, 0 EVs,
    // no ability, forced crit state and battle.randomizer rolls 85 through 100 inclusive.
    [Fact]
    public void EveryDamageRollMatchesShowdown()
    {
        void Check(string id, Combatant source, Combatant target, DamageContext context, int[] expected)
        {
            var actual = Enumerable.Range(85, 16).Select(roll =>
                Formula.Calculate(source, target, Data.Moves[id], context with { Roll = roll }));
            Assert.Equal(expected, actual);
        }
        Check("flamethrower", Build("charizard"), Build("venusaur"), new(),
            [110,110,114,114,116,116,120,120,120,122,122,126,126,128,128,132]);
        Check("earthquake", Build("garchomp") with { Stages = new(Atk: 2), Item = "lifeorb" },
            Build("tyranitar") with { Stages = new(Def: 1) }, new(TargetsHit: 2),
            [172,172,174,174,179,179,182,182,187,187,190,190,195,195,198,203]);
        Check("earthquake", Build("garchomp") with { Stages = new(Atk: -2), Burned = true },
            Build("tyranitar") with { Stages = new(Def: 1) }, new(Critical: true, Terrain: Terrain.Grassy),
            [51,51,51,52,52,54,54,54,55,55,57,57,57,58,58,60]);
        Check("surf", Build("blastoise"), Build("charizard"), new(TargetsHit: 2, Weather: Weather.Rain),
            [116,116,120,120,120,122,122,126,126,128,128,132,132,134,134,138]);
        Check("thunderbolt", Build("pikachu"), Build("blastoise"), new(Terrain: Terrain.Electric),
            [74,74,78,78,78,80,80,80,80,84,84,84,86,86,86,90]);
        Check("tackle", Build("eevee") with { Stages = new(Atk: -3), Burned = true },
            Build("snorlax") with { Stages = new(Def: 2) }, new(), Enumerable.Repeat(3, 16).ToArray());
    }

    [Fact]
    public void NoDamageAndMinimumDamageAreDistinct()
    {
        var c = Build("eevee");
        Assert.Equal(0, Formula.Calculate(c, Build("gengar"), Data.Moves["tackle"]));
        Assert.Equal(0, Formula.Calculate(c, c, Data.Moves["growl"]));
        Assert.Equal(0, Formula.Calculate(c, c, Data.Moves["surf"], new(Weather: Weather.HarshSun)));
        Assert.Equal(0, Formula.Calculate(c, c, Data.Moves["quickattack"], new(Terrain: Terrain.Psychic)));
        Assert.Equal(1, Formula.Calculate(c with { Burned = true }, Build("aggron"), Data.Moves["tackle"], new(PowerOverride: 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Formula.Calculate(c, c, Data.Moves["tackle"], new(Roll: 84)));
    }
}
