using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Formulas;
using Xunit;
using static PokeFight.Tests.SkillFixture;

namespace PokeFight.Tests;

public class HeldItemTests
{
    private static BattleWorld Duel(string item, string species = "snorlax", string ability = "")
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build(species) with { Item = item, Ability = ability }, moves: ["tackle", "protect", "watergun", "quickattack"]);
        w.Spawn(Build(), 1200);
        return w;
    }
    private static HitRequest Hit(string move, int? power = null) => new(1, 0, move, new(100, false, PowerOverride: power));

    [Theory]
    [InlineData("choiceband")]
    [InlineData("choicespecs")]
    [InlineData("choicescarf")]
    public void ChoiceLocksOnlyOnReleaseAndClearsOnRealSwitch(string item)
    {
        var w = new BattleWorld(Data);
        var team = Enumerable.Range(0, 6).Select(_ => new TeamMember(Build() with { Item = item }, "tackle", "protect", "quickattack", "watergun")).ToArray();
        w.BeginPreview(team, team, 3); w.ConfirmTeam(0, [0, 1, 2]); w.ConfirmTeam(1, [0, 1, 2]);
        var u = w.Units[0];
        w.Step(new FrameInput(Skill: 0)); w.Interrupt(0);
        Assert.Null(u.ChoiceSlot);
        w.Step(new FrameInput(Skill: 3)); w.Run(60);
        Assert.Equal(3, u.ChoiceSlot);
        for (int i = 0; i < 3; i++)
        {
            w.Step(new FrameInput(Skill: i)); Assert.Null(u.Skills.Cast);
            Assert.True(u.ItemLocks(i));
        }
        Assert.False(u.ItemLocks(3));
        w.Step(new FrameInput(SwitchTo: 1)); w.Run(41);
        Assert.NotSame(u, w.Units[0]); Assert.Null(u.ChoiceSlot);
        w.Run(330); w.Step(new FrameInput(SwitchTo: 1)); w.Run(41);
        Assert.Same(u, w.Units[0]); w.Step(new FrameInput(Skill: 1)); Assert.NotNull(u.Skills.Cast);
    }

    [Fact]
    public void FocusSashProtectsForFifteenTicksButOnlyAtFullHealth()
    {
        var w = Duel("focussash"); var u = w.Units[0]; var lethal = Hit("tackle", 4000);
        w.Step([], [lethal, lethal]);
        Assert.Equal(1, u.Hp); Assert.Equal("", u.Build.Item); Assert.True(u.IsInvulnerable);
        w.Run(13); w.Step([], [lethal]); Assert.Equal(1, u.Hp);
        w.Step([], [lethal]); Assert.Equal(0, u.Hp);
        w = Duel("focussash"); w.Step([], [Hit("tackle"), lethal]); Assert.Equal(0, w.Units[0].Hp);
    }

    [Fact]
    public void DoubleKickSecondHitCanFinishSash()
    {
        var w = new BattleWorld(Data, durabilityPercent: 10);
        var a = w.Spawn(Build(), moves: ["doublekick"]);
        var b = w.Spawn(Build() with { Item = "focussash" }, 1000);
        w.Step(new FrameInput(Skill: 0)); w.Run(26);
        Assert.Equal(0, b.Hp); Assert.Equal("", b.Build.Item);
        Assert.Equal(2, w.Events.Count(e => e.Action == "hit"));
        Assert.Equal(a.MaxHp, a.Hp);
    }

    [Fact]
    public void BerriesHealOnceAndLumCuresConfusionOrMajorStatus()
    {
        var w = Duel("sitrusberry"); var u = w.Units[0];
        w.Step([], [Hit("tackle", 500)]);
        Assert.Equal("", u.Build.Item); Assert.True(u.Hp > 0);
        Assert.Equal(u.MaxHp - w.Events.Single(e => e.Action == "hit").Damage + u.MaxHp / 4, u.Hp);
        w = Duel("lumberry"); Assert.True(w.TryInflict(0, MajorStatus.Freeze));
        Assert.Equal(MajorStatus.None, w.Units[0].Build.Status); Assert.True(w.TryInflict(0, MajorStatus.Burn));
        w = Duel("lumberry"); w.Step([], [Hit("confuseray")]); Assert.Equal(0, w.Units[0].Conditions.Confusion);
        Assert.Equal("", w.Units[0].Build.Item);
    }

    [Fact]
    public void ResistanceBerryAndPolicyRequireRealSuperEffectiveDamage()
    {
        var w = Duel("chopleberry"); var u = w.Units[0];
        w.Step([], [Hit("tackle")]); Assert.Equal("chopleberry", u.Build.Item);
        int hp = u.Hp; w.Step([], [Hit("karatechop")]); int reduced = hp - u.Hp;
        hp = u.Hp; w.Step([], [Hit("karatechop")]); Assert.Equal((hp - u.Hp) / 2, reduced);
        w = Duel("weaknesspolicy"); u = w.Units[0];
        w.Step([], [Hit("tackle")]); Assert.Equal("weaknesspolicy", u.Build.Item);
        w.Step([], [Hit("karatechop"), Hit("karatechop")]);
        Assert.Equal(2, u.Build.Stages.Atk); Assert.Equal(2, u.Build.Stages.Spa); Assert.Equal("", u.Build.Item);
    }

    [Fact]
    public void WhiteHerbCuresNegativesOnlyOnceAndLeavesPositiveStages()
    {
        var w = Duel("whiteherb"); var u = w.Units[0];
        w.Step([], [new(0, 1, "rapidspin")]);
        w.Spawn(Build() with { Ability = "intimidate" });
        Assert.Equal(0, u.Build.Stages.Atk); Assert.Equal(1, u.Build.Stages.Spe); Assert.Equal("", u.Build.Item);
        w.Spawn(Build() with { Ability = "intimidate" }); Assert.Equal(-1, u.Build.Stages.Atk);
    }

    [Fact]
    public void LeftoversTicksOnlyOnFieldAndOnActiveFrames()
    {
        var w = Duel("leftovers"); var u = w.Units[0];
        w.Step([], [Hit("tackle", 200)]); int hp = u.Hp;
        w.Pause(BattlePhase.FaintSwitchPause, 210); w.Run(358); Assert.Equal(hp, u.Hp);
        w.Step(); Assert.Equal(hp + u.MaxHp / 16, u.Hp);
    }
    [Theory]
    [InlineData("", true)]
    [InlineData("magicguard", false)]
    public void LifeOrbRequiresDamageAndRespectsMagicGuard(string ability, bool recoil)
    {
        var w = Duel("lifeorb", ability: ability); var u = w.Units[0];
        w.Step([], [new(0, 1, "willowisp")]); Assert.Equal(u.MaxHp, u.Hp);
        w.Step([], [new(0, 1, "tackle")]); Assert.Equal(u.MaxHp - (recoil ? u.MaxHp / 10 : 0), u.Hp);
    }
    [Fact]
    public void AssaultVestScarfAndEvioliteAffectOnlyRelevantStats()
    {
        var w = Duel("assaultvest"); w.Step(new FrameInput(Skill: 1)); Assert.Null(w.Units[0].Skills.Cast);
        w.Step(new FrameInput(Skill: 0)); Assert.NotNull(w.Units[0].Skills.Cast);
        w = Duel("choicescarf"); w.Step(); Assert.Equal(w.Units[0].Build.Stats.Spe * 3 / 2, w.Units[0].EffectiveSpeed);
        var f = new DamageFormula(Data);
        int Damage(string id, string move, string item = "") => f.Calculate(Build(), Build(id) with { Item = item }, Data.Moves[move]);
        Assert.True(Damage("eevee", "watergun", "assaultvest") < Damage("eevee", "watergun"));
        Assert.Equal(Damage("eevee", "tackle"), Damage("eevee", "tackle", "assaultvest"));
        foreach (var move in new[] { "tackle", "watergun" })
        {
            Assert.True(Damage("eevee", move, "eviolite") < Damage("eevee", move));
            Assert.Equal(Damage("snorlax", move), Damage("snorlax", move, "eviolite"));
        }
    }

    [Fact]
    public void HeldSelectionIsSingleAndLockedByConfirmation()
    {
        var w = new BattleWorld(Data);
        var team = Enumerable.Range(0, 6).Select(_ => new TeamMember(Build())).ToArray();
        w.BeginPreview(team, team, 3);
        Assert.True(w.ConfigureHeldItem(0, 1, "choiceband"));
        Assert.True(w.ConfigureHeldItem(0, 1, "leftovers"));
        Assert.False(w.ConfigureHeldItem(0, 1, "fullrestore"));
        w.ConfirmTeam(0, [1, 2, 3]); Assert.False(w.ConfigureHeldItem(0, 1, ""));
        w.ConfirmTeam(1, [0, 1, 2]); Assert.Equal("leftovers", w.Units[0].Build.Item);
    }

    [Fact]
    public void SpreadLifeOrbPaysOnlyOnceAcrossWaveFrames()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build() with { Item = "lifeorb" }, moves: ["earthquake"]);
        var near = w.Spawn(Build(), 1000); var far = w.Spawn(Build(), 5000);
        w.Step(new FrameInput(Skill: 0)); w.Run(100);
        Assert.True(near.Hp < near.MaxHp && far.Hp < far.MaxHp);
        Assert.Equal(u.MaxHp - u.MaxHp / 10, u.Hp);
    }

    [Fact]
    public void WhiteHerbReversesSelfDropsAndKeepsShellSmashBoosts()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build() with { Item = "whiteherb" }, moves: ["shellsmash"]);
        w.Step(new FrameInput(Skill: 0)); w.Run(26);
        Assert.Equal(new StatStages(Atk: 2, Spa: 2, Spe: 2), u.Build.Stages);
        Assert.Equal("", u.Build.Item);
    }

    [Fact]
    public void LifeOrbChargesOutgoingUserBeforePivot()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build() with { Item = "lifeorb" }, moves: ["uturn"]);
        w.Spawn(Build(), 1200); w.PreselectPivot(0, Build());
        w.Step(new FrameInput(Skill: 0)); w.Run(60);
        Assert.NotSame(u, w.Units[0]); Assert.Equal(u.MaxHp - u.MaxHp / 10, u.Hp);
        Assert.Equal(w.Units[0].MaxHp, w.Units[0].Hp);
    }
}
