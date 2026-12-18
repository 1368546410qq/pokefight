using PokeFight.Core.Combat;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;
using Xunit;
using static PokeFight.Tests.SkillFixture;

namespace PokeFight.Tests;

public class SuckerPunchCounterTests
{
    [Fact]
    public void CounterDoesNotFireAnUnconditionalDashAtRelease()
    {
        var move = Data.Moves["suckerpunch"];
        Assert.Equal("counter_stance", move.Realtime.Archetype);
        Assert.Equal("self_instant", move.Targeting.Mode);
        Assert.Equal(0.15, move.ChargeTimeSec);
        Assert.DoesNotContain(move.Realtime.Timeline, step => step.GetProperty("action").GetString() == "apply_damage");
    }
    private static BattleWorld Start()
    {
        var world = new BattleWorld(Data);
        world.Spawn(Build(), moves: ["suckerpunch"]);
        world.Spawn(Build(), 4500);
        world.Step(new FrameInput(Skill: 0));
        world.Run(7);
        Assert.Equal(0, world.Units[0].Skills.CounterTicks);
        return world;
    }

    [Theory]
    [InlineData("tackle", 0)]
    [InlineData("thunderbolt", 119)]
    [InlineData("earthquake", 30)]
    public void IncomingDamageIsCancelledAndBackstabIsImmediate(string id, int delay)
    {
        var w = Start();
        var defender = w.Units[0];
        var enemy = w.Units[1];
        w.Run(delay);
        w.Step([], [new(1, 0, id), new(1, 0, "tackle")]);
        Assert.Equal(defender.MaxHp, defender.Hp);
        Assert.True(enemy.Hp < enemy.MaxHp);
        Assert.InRange(defender.Position.X, 3000, 3800);
        Assert.Equal(21, defender.InvulnerabilityRemaining);
        Assert.Equal(0, defender.Skills.CounterTicks);
        Assert.Equal(450, defender.Skills.Cooldown(0));
        w.Run(20);
        Assert.True(defender.IsInvulnerable);
        w.Step([], [new(1, 0, "tackle")]);
        Assert.True(defender.Hp < defender.MaxHp);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StatusOrSilenceExpiresAfterExactly120ActiveTicks(bool status)
    {
        var w = Start();
        var defender = w.Units[0];
        w.Step([], status ? [new(1, 0, "willowisp")] : []);
        Assert.Equal(120, defender.Skills.CounterTicks);
        w.Pause(BattlePhase.TeamPreview, 60);
        w.Run(179);
        Assert.Equal(1, defender.Skills.CounterTicks);
        Assert.Equal(0, defender.Skills.Cooldown(0));
        w.Step([], [new(1, 0, "tackle")]);
        Assert.True(defender.Hp < defender.MaxHp);
        Assert.Equal(w.Units[1].MaxHp, w.Units[1].Hp);
        Assert.Equal(450, defender.Skills.Cooldown(0));
        w.Run(448);
        w.Step(new FrameInput(Skill: 0));
        Assert.Null(defender.Skills.Cast);
        w.Step(new FrameInput(Skill: 0));
        Assert.NotNull(defender.Skills.Cast);
    }

    [Fact]
    public void AllyAndUnrelatedHitsDoNotConsumeCounterAndPsychicTerrainStopsBackstab()
    {
        var w = Start();
        var ally = w.Spawn(Build(), team: 0);
        var enemy = w.Units[1];
        w.Step([], [new(1, 2, "tackle"), new(2, 0, "earthquake")]);
        Assert.True(ally.Hp < ally.MaxHp);
        Assert.Equal(120, w.Units[0].Skills.CounterTicks);
        w.Terrain = Terrain.Psychic;
        w.Step([], [new(1, 0, "tackle")]);
        Assert.True(w.Units[0].IsInvulnerable);
        Assert.Equal(enemy.MaxHp, enemy.Hp);
    }

    [Fact]
    public void ActualBeamCastTriggersCounterWithoutManualHitRequest()
    {
        var w = new BattleWorld(Data);
        var source = w.Spawn(Build(), moves: ["thunderbolt"]);
        var defender = w.Spawn(Build(), 4000, moves: ["suckerpunch"]);
        w.Step([new(Skill: 0), new(Skill: 0)]);
        w.Run(28);
        Assert.True(source.Hp < source.MaxHp);
        Assert.Equal(defender.MaxHp, defender.Hp);
        Assert.True(defender.Position.X < 0);
    }
}

internal static class SkillFixture
{
    internal static readonly DataRegistry Data = DataRegistry.Load(Path.Combine(AppContext.BaseDirectory, "data"));
    internal static Combatant Build(string species = "snorlax") => new(Data.Species[species], Data.Natures["hardy"]);
    internal static void Run(this BattleWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }
}
