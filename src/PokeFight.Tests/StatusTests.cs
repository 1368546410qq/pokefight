using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Formulas;
using Xunit;
using static PokeFight.Tests.SkillFixture;

namespace PokeFight.Tests;

public class StatusTests
{
    private static BattleWorld Fight(string attack, string response = "tackle", string ability = "")
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build(), moves: [attack]);
        w.Spawn(Build() with { Ability = ability }, 1500, moves: [response]);
        return w;
    }
    [Theory]
    [InlineData("willowisp", MajorStatus.Burn)]
    [InlineData("toxic", MajorStatus.Toxic)]
    [InlineData("poisonpowder", MajorStatus.Poison)]
    [InlineData("spore", MajorStatus.Sleep)]
    [InlineData("thunderwave", MajorStatus.Paralysis)]
    public void StatusCastsAreExclusiveAndRespectMistyTerrain(string move, MajorStatus status)
    {
        var w = Fight(move);
        w.Step(new FrameInput(Skill: 0)); w.Run(26);
        Assert.Equal(status, w.Units[1].Build.Status);
        Assert.False(w.TryInflict(1, MajorStatus.Freeze));
        w.Terrain = Terrain.Misty;
        w.Step([], [new(1, 0, move)]);
        Assert.Equal(MajorStatus.None, w.Units[0].Build.Status);
        w.Step([new(Jump: true)], [new(1, 0, move)]);
        Assert.Equal(status, w.Units[0].Build.Status);
    }

    [Theory]
    [InlineData(MajorStatus.Burn, 1, 1)]
    [InlineData(MajorStatus.Poison, 2, 2)]
    [InlineData(MajorStatus.Toxic, 1, 2)]
    public void ResidualDamageUsesActiveTime(MajorStatus kind, int first, int second)
    {
        var w = Fight("tackle"); var u = w.Units[0];
        w.TryInflict(0, kind);
        w.Run(119);
        w.Pause(BattlePhase.FaintSwitchPause, 210); w.Run(210);
        Assert.Equal(u.MaxHp, u.Hp);
        w.Step(); Assert.Equal(u.MaxHp - u.MaxHp * first / 16, u.Hp);
        w.Run(120); Assert.Equal(u.MaxHp - u.MaxHp * first / 16 - u.MaxHp * second / 16, u.Hp);
    }

    [Fact]
    public void FreezeBlocksControlUntilStruggleThawOrFire()
    {
        var w = Fight("tackle", "scald"); var u = w.Units[0];
        Assert.True(w.TryInflict(0, MajorStatus.Freeze));
        for (int i = 0; i < 24; i++) w.Step(new FrameInput(X: i % 2 == 0 ? 1000 : -1000, Skill: 0, Dodge: true));
        Assert.Equal(0, u.Position.X); Assert.Null(u.Skills.Cast);
        Assert.Equal(12, u.Conditions.Remaining);
        w.Step([], [new(1, 0, "ember")]);
        Assert.NotEqual(MajorStatus.Freeze, u.Build.Status);
        w.TryInflict(1, MajorStatus.Freeze);
        w.Step([default, new(Skill: 0)]);
        Assert.Equal(MajorStatus.None, w.Units[1].Build.Status);
        Assert.NotNull(w.Units[1].Skills.Cast);
    }

    [Fact]
    public void SleepBlocksMovementButSleepTalkCallsAnAttackAndBigHitsWake()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(), moves: ["tackle", "sleeptalk"]);
        var v = w.Spawn(Build(), 1200);
        w.Terrain = Terrain.Electric; Assert.False(w.TryInflict(0, MajorStatus.Sleep));
        w.Terrain = Terrain.None; Assert.True(w.TryInflict(0, MajorStatus.Sleep));
        w.Step(new FrameInput(X: 1000, Jump: true, Skill: 0));
        Assert.Null(u.Skills.Cast); Assert.Equal(0, u.Position.X);
        w.Step(new FrameInput(Skill: 1)); w.Run(60);
        Assert.True(v.Hp < v.MaxHp);
        w.Step([], [new(1, 0, "tackle", new(100, false, PowerOverride: 450))]);
        Assert.Equal(MajorStatus.None, u.Build.Status);
    }
    [Fact]
    public void TauntEncoreConfusionAndFlinchAffectActualInputs()
    {
        var w = new BattleWorld(Data); var u = w.Spawn(Build(), moves: ["protect", "tackle", "thunder"]);
        w.Spawn(Build(), 1000);
        w.Step([], [new(1, 0, "taunt")]);
        w.Step(new FrameInput(Skill: 0)); Assert.Null(u.Skills.Cast);
        w.Step(new FrameInput(Skill: 1)); w.Run(120);
        w.Step([], [new(1, 0, "encore")]);
        w.Step(new FrameInput(Skill: 2)); Assert.Equal("tackle", u.Skills.Cast?.Move.Id);
        w.Step([], [new(1, 0, "fakeout"), new(1, 0, "confuseray")]);
        Assert.Null(u.Skills.Cast); Assert.Equal(24, u.Skills.StunTicks); Assert.Equal(360, u.Conditions.Confusion);
        w.Run(360); Assert.Equal(0, u.Conditions.Encore); Assert.Equal(0, u.Conditions.Taunt);
    }

    [Fact]
    public void BindTicksAndClearsOnExitButSleepPersists()
    {
        var w = new BattleWorld(Data);
        TeamMember[] team = Enumerable.Range(0, 6).Select(i => new TeamMember(Build())).ToArray();
        w.BeginPreview(team, team, 3); w.ConfirmTeam(0, [0, 1, 2]); w.ConfirmTeam(1, [0, 1, 2]);
        var u = w.Units[0];
        w.Step([], [new(1, 0, "bind")]); var hp = u.Hp;
        w.Run(120); Assert.Equal(hp - u.MaxHp / 8, u.Hp);
        w.Step([new(PivotTo: 1)], [new(1, 0, "confuseray"), new(0, 1, "uturn")]);
        Assert.Equal(0, u.BoundTicks); Assert.Equal(0, u.Conditions.Confusion);
        w.TryInflict(0, MajorStatus.Sleep); var sleeping = w.Units[0];
        w.Step(new FrameInput(SwitchTo: 1)); w.Run(60);
        Assert.Equal(MajorStatus.Sleep, sleeping.Build.Status); Assert.Equal(219, sleeping.Conditions.Remaining);
    }

    [Fact]
    public void DisguiseAbsorbsOnceAndContactRecoilDoesNotTriggerOnGuard()
    {
        var w = Fight("tackle", ability: "disguise"); var u = w.Units[1];
        w.Step([], [new(0, 1, "tackle"), new(0, 1, "tackle")]);
        Assert.True(u.DisguiseBroken); Assert.Equal(15, u.InvulnerabilityRemaining);
        Assert.Equal(u.MaxHp - u.MaxHp / 8, u.Hp);
        w.Run(15); var hp = u.Hp; w.Step([], [new(0, 1, "tackle")]); Assert.True(u.Hp < hp);
        w = Fight("tackle", "protect", "roughskin"); var a = w.Units[0];
        w.Step([default, new(Skill: 0)]); w.Run(5); w.Step([], [new(0, 1, "tackle")]);
        Assert.Equal(a.MaxHp, a.Hp); w.Run(60); w.Step([], [new(0, 1, "tackle")]);
        Assert.Equal(a.MaxHp - a.MaxHp / 8, a.Hp);
    }

    [Fact]
    public void ParalysisStaggersForFifteenFramesAndFlinchForTwentyFour()
    {
        var w = Fight("tackle");
        var u = w.Units[0];
        w.TryInflict(0, MajorStatus.Paralysis);
        w.Run(209);
        for (int i = 0; i < 15; i++) w.Step(new FrameInput(X: 1000));
        Assert.Equal(0, u.Position.X);
        w.Step(new FrameInput(X: 1000)); Assert.True(u.Position.X > 0);
        w.Step([], [new(1, 0, "fakeout")]); var position = u.Position;
        for (int i = 0; i < 24; i++) w.Step(new FrameInput(X: 1000));
        Assert.Equal(position, u.Position);
        w.Step(new FrameInput(X: 1000)); Assert.NotEqual(position, u.Position);
    }

    [Fact]
    public void ConfusionUsesSeededRollAndCancelsBeforeCooldown()
    {
        var w = Fight("tackle"); var u = w.Units[0];
        w.Step([], [new(1, 0, "confuseray")]); w.Step(new FrameInput(Skill: 0));
        Assert.Null(u.Skills.Cast); Assert.Equal(0, u.Skills.Cooldown(0)); Assert.Equal(u.MaxHp - u.MaxHp / 16, u.Hp);
    }

    [Fact]
    public void ShadowTagDamagesTrappedFightersAndEndsOnSourceExit()
    {
        var w = new BattleWorld(Data);
        TeamMember[] team = Enumerable.Range(0, 6).Select(i => new TeamMember(Build())).ToArray();
        var enemy = team.ToArray(); enemy[0] = new(Build() with { Ability = "shadowtag" });
        w.BeginPreview(team, enemy, 3); w.ConfirmTeam(0, [0, 1, 2]); w.ConfirmTeam(1, [0, 1, 2]);
        var u = w.Units[0]; w.Run(120);
        Assert.Equal(u.MaxHp - u.MaxHp / 16, u.Hp);
        w.Step([default, new(SwitchTo: 1)]); w.Run(120);
        Assert.Equal(u.MaxHp - u.MaxHp / 16, u.Hp); Assert.False(w.Trapped(0));
    }

    [Fact]
    public void StormDrainRedirectsAndWaterAbsorbHeals()
    {
        var w = Fight("watergun");
        var drain = w.Spawn(Build() with { Ability = "stormdrain" }, 0, 5000, team: 1);
        w.Step(new FrameInput(Skill: 0)); w.Run(30);
        Assert.Equal(1, drain.Build.Stages.Spa); Assert.Equal(w.Units[1].MaxHp, w.Units[1].Hp);
        w = Fight("watergun", ability: "waterabsorb"); var u = w.Units[1];
        w.Step([], [new(0, 1, "tackle")]); Assert.True(u.Hp < u.MaxHp);
        w.Step([], [new(0, 1, "watergun")]); Assert.Equal(u.MaxHp, u.Hp);
    }

    [Theory]
    [InlineData(MajorStatus.Sleep)]
    [InlineData(MajorStatus.Freeze)]
    public void IncapacitationEndsAnActiveCounterAndStartsCooldown(MajorStatus status)
    {
        var w = Fight("suckerpunch");
        var u = w.Units[0];
        w.Step(new FrameInput(Skill: 0)); w.Run(8);
        Assert.Equal(120, u.Skills.CounterTicks);
        Assert.True(w.TryInflict(0, status));
        Assert.Equal(0, u.Skills.CounterTicks);
        Assert.Equal(450, u.Skills.Cooldown(0));
        w.Step([], [new(1, 0, "tackle")]);
        Assert.True(u.Hp < u.MaxHp);
        Assert.Equal(w.Units[1].MaxHp, w.Units[1].Hp);
    }

    [Fact]
    public void ToxicRestartsAtOneLayerWhenTheSameFighterReturns()
    {
        var w = new BattleWorld(Data);
        TeamMember[] team = Enumerable.Range(0, 6).Select(_ => new TeamMember(Build())).ToArray();
        w.BeginPreview(team, team, 3); w.ConfirmTeam(0, [0, 1, 2]); w.ConfirmTeam(1, [0, 1, 2]);
        var u = w.Units[0];
        Assert.True(w.TryInflict(0, MajorStatus.Toxic));
        w.Run(240);
        w.Step([new(PivotTo: 1)], [new(0, 1, "uturn")]);
        Assert.NotSame(u, w.Units[0]);
        w.Step([new(PivotTo: 1)], [new(0, 1, "uturn")]);
        Assert.Same(u, w.Units[0]);
        int hp = u.Hp;
        w.Run(119); Assert.Equal(hp, u.Hp);
        w.Step(); Assert.Equal(hp - u.MaxHp / 16, u.Hp);
    }

    [Fact]
    public void SnoreOnlyWorksAsleepAndSleepExpires()
    {
        var w = Fight("snore"); var u = w.Units[0];
        w.Step(new FrameInput(Skill: 0)); Assert.Null(u.Skills.Cast);
        w.TryInflict(0, MajorStatus.Sleep);
        w.Step(new FrameInput(Skill: 0)); w.Run(26);
        Assert.True(w.Units[1].Hp < w.Units[1].MaxHp);
        w.Run(213); Assert.Equal(MajorStatus.None, u.Build.Status);
    }
}
