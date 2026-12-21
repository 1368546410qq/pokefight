using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Formulas;
using Xunit;
using static PokeFight.Tests.SkillFixture;

namespace PokeFight.Tests;

public class SwitchingTests
{
    private static TeamMember[] Six(Combatant? first = null, Combatant? second = null) =>
    [new(first ?? Build(), "uturn", "substitute", "batonpass", "earthquake"), new(second ?? Build("charizard"), "tackle"),
        new(Build("gengar")), new(Build("pikachu")), new(Build("eevee")), new(Build("blastoise"))];

    private static BattleWorld Duel(Combatant? first = null, Combatant? second = null, string ability = "")
    {
        var w = new BattleWorld(Data);
        w.BeginPreview(Six(first, second), Six(Build() with { Ability = ability }), 3);
        Assert.True(w.ConfirmTeam(0, [0, 1, 2]));
        Assert.True(w.ConfirmTeam(1, [0, 1, 2]));
        return w;
    }

    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    public void PreviewRequiresDistinctSlotsPreservesLeadAndTimesOut(int count)
    {
        var w = new BattleWorld(Data);
        w.BeginPreview(Six(), Six(), count);
        Assert.False(w.ConfirmTeam(0, [0, 1]));
        Assert.False(w.ConfirmTeam(0, new int[count]));
        Assert.False(w.ConfirmTeam(0, Enumerable.Range(7, count).ToArray()));
        Assert.True(w.ConfirmTeam(0, Enumerable.Range(0, count).Reverse().ToArray()));
        Assert.False(w.ConfirmTeam(0, Enumerable.Range(0, count).ToArray()));
        w.Run(w.PauseTicks - 1);
        Assert.Equal(BattlePhase.TeamPreview, w.Phase);
        w.Step();
        Assert.Equal(BattlePhase.Active, w.Phase);
        Assert.Equal(count, w.Teams[1].Members.Count);
        Assert.Equal(count == 3 ? "gengar" : "blastoise", w.Units[0].Build.Species.Id);
        Assert.Equal(0, w.ActiveTicks);
    }

    [Fact]
    public void NormalSwitchTanksHitDuringDeploymentAndDoesNotStopOpponent()
    {
        var w = Duel();
        var old = w.Units[0];
        var pos = w.Units[1].Position;
        w.Step([new(SwitchTo: 1), new(X: 1000)]);
        w.Run(19);
        Assert.Same(old, w.Units[0]);
        Assert.NotEqual(pos, w.Units[1].Position);
        w.Step([], [new(1, 0, "watergun")]);
        var incoming = w.Units[0];
        Assert.Equal("charizard", incoming.Build.Species.Id);
        Assert.Equal((old.Position.X, 600, old.Position.Z), (incoming.Position.X, incoming.Position.Y, incoming.Position.Z));
        Assert.True(incoming.Hp < incoming.MaxHp);
        Assert.False(incoming.IsInvulnerable);
        Assert.Equal(SwitchPhase.Deploying, w.Teams[0].Phase);
        w.Step(new FrameInput(Skill: 0, X: 1000, Dodge: true));
        Assert.Null(incoming.Skills.Cast);
        Assert.Equal((old.Position.X, 600, old.Position.Z), (incoming.Position.X, incoming.Position.Y, incoming.Position.Z));
        w.Run(20);
        Assert.Equal(330, w.Teams[0].Cooldown);
        w.Run(328);
        w.Step(new FrameInput(SwitchTo: 1));
        Assert.Equal(SwitchPhase.Ready, w.Teams[0].Phase);
        w.Step(new FrameInput(SwitchTo: 1));
        Assert.Equal(SwitchPhase.Recalling, w.Teams[0].Phase);
    }

    [Theory]
    [InlineData("shadowtag", "eevee", "", false)]
    [InlineData("shadowtag", "gengar", "", true)]
    [InlineData("arenatrap", "charizard", "", true)]
    [InlineData("arenatrap", "eevee", "", false)]
    [InlineData("magnetpull", "scizor", "", false)]
    [InlineData("shadowtag", "eevee", "shedshell", true)]
    public void AbilityLocksRespectExceptions(string ability, string species, string item, bool allowed)
    {
        var w = Duel(Build(species) with { Item = item }, ability: ability);
        w.Step(new FrameInput(SwitchTo: 1));
        Assert.Equal(allowed, w.Teams[0].Phase == SwitchPhase.Recalling);
    }

    [Fact]
    public void BindBlocksManualButNotPreselectedDamagingPivot()
    {
        var w = Duel();
        w.Step([], [new(1, 0, "bind")]);
        w.Step(new FrameInput(SwitchTo: 1));
        Assert.Equal(SwitchPhase.Ready, w.Teams[0].Phase);
        w.Step([new(PivotTo: 2)], [new(0, 1, "voltswitch")]);
        Assert.Equal("gengar", w.Units[0].Build.Species.Id);
        Assert.Equal(12, w.Units[0].InvulnerabilityRemaining);
        Assert.Equal(0, w.Teams[0].Cooldown);
    }

    [Fact]
    public void BatonPassTransfersSubstituteAndStagesOnlyToChosenReserve()
    {
        var w = Duel(Build() with { Stages = new(Atk: 2) });
        var lead = w.Units[0];
        w.Step(new FrameInput(Skill: 1));
        w.Run(45);
        w.Step(new FrameInput(Skill: 2));
        w.Run(26);
        Assert.Equal(60, lead.Skills.PivotTicks);
        w.Step(new FrameInput(SwitchTo: 1));
        Assert.Equal(12, w.Units[0].InvulnerabilityRemaining);
        Assert.Equal(2, w.Units[0].Build.Stages.Atk);
        Assert.Equal(lead.MaxHp / 4, w.Units[0].SubstituteHp);
        Assert.Equal(0, lead.Build.Stages.Atk);
        Assert.Equal(0, lead.SubstituteHp);
    }

    [Fact]
    public void AlreadyLaunchedSphereHitsIncomingMember()
    {
        var right = Six();
        right[0] = new(Build(), "aurasphere");
        var w = new BattleWorld(Data);
        w.BeginPreview(Six(), right, 3);
        w.ConfirmTeam(0, [0, 1, 2]); w.ConfirmTeam(1, [0, 1, 2]);
        var lead = w.Units[0];
        w.Step([default, new(Skill: 0)]);
        w.Run(16);
        w.Step(new FrameInput(SwitchTo: 1));
        w.Run(30);
        Assert.Equal(lead.MaxHp, lead.Hp);
        Assert.True(w.Units[0].Hp < w.Units[0].MaxHp);
    }

    [Theory]
    [InlineData("voltswitch")]
    [InlineData("partingshot")]
    [InlineData("flipturn")]
    public void PivotCastsOnlySwitchOnSuccess(string id)
    {
        var left = Six(); left[0] = new(Build(), id);
        var w = new BattleWorld(Data);
        w.BeginPreview(left, Six(), 3);
        w.ConfirmTeam(0, [0, 1, 2]); w.ConfirmTeam(1, [0, 1, 2]);
        if (id == "flipturn")
        {
            Assert.Equal(2, w.Units[0].Skills.Moves[0].Targeting.Range);
            for (int i = 0; i < 100 && w.Units[0].Position.X < 2400; i++) w.Step(new FrameInput(X: 1000, Z: -250));
        }
        w.Step(new FrameInput(PivotTo: 1, Skill: 0, Aim: new(-8000, 3000)));
        w.Run(150);
        Assert.Equal("snorlax", w.Units[0].Build.Species.Id);
        w.Step(new FrameInput(Skill: 0, Aim: new(3600, -550)));
        w.Run(26);
        Assert.Equal("charizard", w.Units[0].Build.Species.Id);
        if (id == "partingshot") Assert.Equal(-1, w.Units[1].Build.Stages.Spa);
    }

    [Fact]
    public void ForcedPivotDefaultsToFirstLivingReserveAfterSixtyActiveFrames()
    {
        var w = Duel();
        var lead = w.Units[0];
        w.Step([], [new(0, 1, "uturn")]);
        w.Run(59);
        Assert.Same(lead, w.Units[0]);
        w.Step();
        Assert.Equal("charizard", w.Units[0].Build.Species.Id);
        Assert.Equal(12, w.Units[0].InvulnerabilityRemaining);
    }

    [Fact]
    public void ToxicSpikesAreAbsorbedByGroundedPoisonAndBootsBlockEveryHazard()
    {
        var w = Duel(second: Build("eevee") with { Item = "heavydutyboots" });
        var traps = w.Teams[0].Hazards;
        foreach (string id in new[] { "stealthrock", "spikes", "toxicspikes", "stickyweb" }) traps.Add(id);
        w.Step(new FrameInput(SwitchTo: 1));
        w.Run(41);
        Assert.Equal(w.Units[0].MaxHp, w.Units[0].Hp);
        Assert.Equal(PoisonKind.None, w.Units[0].Poison);
        Assert.Equal(0, w.Units[0].Build.Stages.Spe);
        Assert.Equal(1, traps.ToxicSpikes);
        w.Step([new(PivotTo: 2)], [new(0, 1, "uturn")]);
        Assert.Equal(0, traps.ToxicSpikes);
        Assert.Equal(PoisonKind.None, w.Units[0].Poison);
        Assert.Equal(329, w.Teams[0].Cooldown);
    }

    private static HitRequest Lethal(int side) => new(1 - side, side, "watergun", new(100, false, PowerOverride: 20000));

    [Fact]
    public void FaintFreezesWorldThenReadiesReplacementAndEndsOnlyOnLastKo()
    {
        var w = Duel();
        w.Step([default, new(Dodge: true)], [Lethal(0)]);
        Assert.Equal(210, w.PauseTicks);
        int cd = w.Units[1].CooldownRemaining;
        w.Step([new(SwitchTo: 2), new(X: 1000)], [Lethal(1)]);
        w.Run(209);
        Assert.Equal(BattlePhase.SwitchReady, w.Phase);
        Assert.Equal(30, w.PauseTicks);
        Assert.Equal("gengar", w.Units[0].Build.Species.Id);
        Assert.Equal(cd, w.Units[1].CooldownRemaining);
        w.Run(30);
        w.Step([], [Lethal(0)]);
        w.Run(240);
        Assert.Equal("charizard", w.Units[0].Build.Species.Id);
        w.Step([], [Lethal(0)]);
        Assert.Equal(BattlePhase.Finished, w.Phase);
        Assert.Equal(1, w.Winner);
    }

    [Theory]
    [InlineData("charizard", "", 2)]
    [InlineData("eevee", "", 8)]
    [InlineData("charizard", "heavydutyboots", 0)]
    public void RockAppliesTypeMultiplierOnceOnLanding(string id, string item, int divisor)
    {
        var w = Duel(second: Build(id) with { Item = item });
        w.Teams[0].Hazards.Add("stealthrock");
        w.Step(new FrameInput(SwitchTo: 1));
        w.Run(48);
        var unit = w.Units[0];
        Assert.Equal(divisor == 0 ? 0 : unit.MaxHp / divisor, unit.MaxHp - unit.Hp);
    }

    [Fact]
    public void LayerCapsPoisonAndWebApplyToGroundedTargets()
    {
        var w = Duel(second: Build("eevee"));
        var traps = w.Teams[0].Hazards;
        for (int i = 0; i < 4; i++) { traps.Add("spikes"); traps.Add("toxicspikes"); traps.Add("stickyweb"); }
        w.Step(new FrameInput(SwitchTo: 1));
        w.Run(41);
        var u = w.Units[0];
        Assert.Equal(u.MaxHp / 4, u.MaxHp - u.Hp);
        Assert.Equal(-1, u.Build.Stages.Spe);
        Assert.Equal(PoisonKind.Toxic, u.Poison);
        w.Run(120);
        Assert.Equal(u.MaxHp / 4 + u.MaxHp / 16, u.MaxHp - u.Hp);
        w.Step([], [new(0, 1, "rapidspin")]);
        Assert.Equal(0, traps.Spikes);
        Assert.Equal(0, u.Build.Stages.Spe);
    }

    [Fact]
    public void SwitchCannotCancelCommittedAttackOrChooseUnavailableBench()
    {
        var w = Duel();
        w.Step(new FrameInput(Skill: 3, SwitchTo: 8));
        w.Run(20);
        w.Step(new FrameInput(SwitchTo: 1));
        Assert.NotNull(w.Units[0].Skills.Cast);
        Assert.Equal(SwitchPhase.Ready, w.Teams[0].Phase);
    }

    [Fact]
    public void SwitchIntoFatalHazardPromptsAgainBeforeResuming()
    {
        var w = Duel(second: Build("shedinja"));
        w.Teams[0].Hazards.Add("stealthrock");
        w.Step([], [Lethal(0)]);
        w.Run(210);
        Assert.Equal(210, w.PauseTicks);
        Assert.Equal(BattlePhase.FaintSwitchPause, w.Phase);
        w.Run(240);
        Assert.Equal(1, w.Teams[0].Alive);
        Assert.Equal("gengar", w.Units[0].Build.Species.Id);
    }

    [Fact]
    public void SameTickPoisonKnockoutsHaveIndependentReplacementChoices()
    {
        var w = new BattleWorld(Data);
        w.BeginPreview(Six(second: Build("eevee")), Six(second: Build("eevee")), 3);
        w.ConfirmTeam(0, [0, 1, 2]); w.ConfirmTeam(1, [0, 1, 2]);
        foreach (var team in w.Teams) team.Hazards.Add("toxicspikes");
        w.Step([new(SwitchTo: 1), new(SwitchTo: 1)]);
        w.Run(41 + 120 * 9);
        Assert.Equal(BattlePhase.FaintSwitchPause, w.Phase);
        Assert.All(w.Units, u => Assert.Equal(0, u.Hp));
        w.Step([new(SwitchTo: 1), new(SwitchTo: 2)]);
        w.Run(239);
        Assert.Equal("snorlax", w.Units[0].Build.Species.Id);
        Assert.Equal("gengar", w.Units[1].Build.Species.Id);
    }

    [Theory]
    [InlineData("stealthrock")]
    [InlineData("spikes")]
    [InlineData("toxicspikes")]
    [InlineData("stickyweb")]
    public void ActualFieldCastsUseGroundWheelAndDefogClearsBothSides(string id)
    {
        var left = Six(); left[0] = new(Build(), id, "defog");
        var w = new BattleWorld(Data);
        w.BeginPreview(left, Six(), 3);
        w.ConfirmTeam(0, [0, 1, 2]); w.ConfirmTeam(1, [0, 1, 2]);
        w.Step(new FrameInput(Skill: 0));
        Assert.Equal("ground_circle", w.Units[0].Skills.Cast!.Wheel.Shape.Mode);
        w.Run(45);
        var traps = w.Teams[1].Hazards;
        Assert.True(traps.Rocks || traps.Web || traps.Spikes > 0 || traps.ToxicSpikes > 0);
        w.Teams[0].Hazards.Add("spikes");
        w.Step(new FrameInput(Skill: 1));
        w.Run(27);
        Assert.All(w.Teams, t => Assert.False(t.Hazards.Rocks || t.Hazards.Web || t.Hazards.Spikes > 0 || t.Hazards.ToxicSpikes > 0));
    }
}
