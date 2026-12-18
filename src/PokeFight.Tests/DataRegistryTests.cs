using PokeFight.Core.Data;
using Xunit;

namespace PokeFight.Tests;

public sealed class DataRegistryTests
{
    private static readonly string Data = Path.Combine(AppContext.BaseDirectory, "data");
    private static readonly Lazy<DataRegistry> Snapshot = new(() => DataRegistry.Load(Path.Combine(Data, "generated"), null));
    private static DataRegistry Registry => Snapshot.Value;

    [Fact]
    public void WholeNationalDexAndFormsAreAvailable()
    {
        Assert.Equal(1416, Registry.Species.Count);
        Assert.Equal(Enumerable.Range(1, 1025), Registry.Species.Values.Select(s => s.Num).Distinct().Order());
        Assert.Equal(45, Registry.Species["bulbasaur"].BaseStats.Hp);
        Assert.Contains("tackle", Registry.Species["bulbasaur"].Learnset);
        Assert.Equal("charizard", Registry.Species["charizardmegax"].BaseSpecies);
        Assert.Contains("flamethrower", Registry.Species["charizardmegax"].Learnset);
        Assert.All(Registry.Species.Values, s => Assert.NotEmpty(s.Learnset));
        Assert.Equal("chlorophyll", Registry.Species["bulbasaur"].Abilities["H"]);
        Assert.Equal(317, Registry.Abilities.Count);
        Assert.Equal(581, Registry.Items.Count);
        Assert.True(Registry.Items["sitrusberry"].IsBerry);
    }

    [Fact]
    public void NaturesAndAttackByDefenseMatrixUseShowdownSemantics()
    {
        Assert.Equal(25, Registry.Natures.Count);
        Assert.Equal("atk", Registry.Natures["adamant"].Plus);
        Assert.Equal("spa", Registry.Natures["adamant"].Minus);
        Assert.Null(Registry.Natures["hardy"].Plus);
        Assert.Equal(18, Registry.TypeChart.Count);
        Assert.All(Registry.TypeChart.Values, row => Assert.Equal(18, row.Count));
        Assert.Equal(0, Registry.TypeChart["Electric"]["Ground"]);
        Assert.Equal(2, Registry.TypeChart["Fire"]["Grass"]);
        Assert.Equal(0.5, Registry.TypeChart["Grass"]["Fire"]);
        Assert.Equal(1, Registry.TypeChart["Normal"]["Water"]);
    }

    [Fact]
    public void AllMovesHaveFallbacksWithCorrectPpAndCooldown()
    {
        Assert.Equal(951, Registry.Moves.Count);
        Assert.Equal("Fire", Registry.Moves["hiddenpowerfire"].Base.Type);
        Assert.Equal("Ice", Registry.Moves["hiddenpowerice"].Base.Type);
        Assert.All(Registry.Moves.Values, m =>
        {
            Assert.Equal(m.Id, m.Realtime.ShowdownId);
            Assert.Equal(m.Base.BasePP == 1 ? 1 : m.Base.BasePP * 8 / 5, m.EffectivePP);
            Assert.Equal(m.EffectivePP == 1 ? 30 : 60d / m.EffectivePP, m.CooldownSec, 8);
            Assert.Equal(m.ChargeTimeSec, m.Realtime.Timeline[1].GetProperty("atSec").GetDouble());
        });
    }

    [Fact]
    public void AcceptanceMovesAndTargetingUseSourceAccuracyAndPriority()
    {
        var punch = Registry.Moves["suckerpunch"];
        Assert.Equal(7.5, punch.CooldownSec);
        Assert.False(punch.Targeting.AutoLock);
        var aura = Registry.Moves["aurasphere"];
        Assert.Equal(1.875, aura.CooldownSec);
        Assert.True(aura.Targeting.AutoLock);
        Assert.Equal("auto_lock_range", aura.Targeting.Mode);
        Assert.True(punch.ChargeTimeSec < aura.ChargeTimeSec);
        Assert.True(Registry.Moves["thunder"].Targeting.AccuracyScaleFactor <
                    Registry.Moves["thunderbolt"].Targeting.AccuracyScaleFactor);
        Assert.Equal("ground_only", Registry.Moves["earthquake"].Realtime.Verticality.HitLayer);
        Assert.True(Registry.Moves["earthquake"].Realtime.Doubles.FriendlyFire);
        Assert.Equal(0.75, Registry.Moves["earthquake"].Realtime.Doubles.SpreadMultiplier);
    }

    [Fact]
    public void PartialOverridesAreRecursiveAndDoNotMutateFallbacks()
    {
        var patched = WithOverrides("""
            { "id":"suckerpunch", "overrides":{"effectivePP":16,"cooldownSec":null,"chargeTimeSec":0.15},
              "targeting":{"range":10}, "vfx":{"cameraShake":0.5} }
            """, """
            { "id":"aurasphere", "overrides":{"effectivePP":16,"cooldownSec":4.25},
              "timeline":[{"atSec":0.1,"action":"apply_damage"}] }
            """);
        var punch = patched.Moves["suckerpunch"];
        Assert.Equal(3.75, punch.CooldownSec);
        Assert.Equal(10, punch.Targeting.Range);
        Assert.Equal(Registry.Moves[punch.Id].Targeting.Mode, punch.Targeting.Mode);
        Assert.Equal(0.15, punch.Realtime.Timeline[1].GetProperty("atSec").GetDouble(), 8);
        Assert.Equal(4.25, patched.Moves["aurasphere"].CooldownSec);
        Assert.Single(patched.Moves["aurasphere"].Realtime.Timeline);
        Assert.Equal(7.5, Registry.Moves[punch.Id].CooldownSec);
    }

    [Theory]
    [InlineData("""{"id":"missing"}""")]
    [InlineData("""{"id":"aurasphere","targeting":{"rang":2}}""")]
    [InlineData("""{"id":"aurasphere","overrides":{"effectivePP":0}}""")]
    [InlineData("""{"id":"aurasphere","chargeTimeSec":null}""")]
    [InlineData("""{"id":"aurasphere","timeline":[{"atSec":-1,"action":"hit"}]}""")]
    public void RejectsBrokenCustomFilesWithFilename(string json)
    {
        var error = Assert.Throws<InvalidDataException>(() => WithOverrides(json));
        Assert.Contains("0.json", error.Message);
    }

    [Fact]
    public void DuplicateCustomMovesAreRejected()
    {
        const string patch = """{"id":"suckerpunch"}""";
        Assert.Throws<InvalidDataException>(() => WithOverrides(patch, patch));
    }

    private static DataRegistry WithOverrides(params string[] patches)
    {
        var directory = Directory.CreateTempSubdirectory("pokefight-tests-");
        try
        {
            for (var i = 0; i < patches.Length; i++)
                File.WriteAllText(Path.Combine(directory.FullName, $"{i}.json"), patches[i]);
            return DataRegistry.Load(Path.Combine(Data, "generated"), directory.FullName);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
