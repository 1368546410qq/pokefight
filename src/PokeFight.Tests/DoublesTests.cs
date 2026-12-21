using Microsoft.Extensions.Logging.Abstractions;
using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Formulas;
using PokeFight.Core.Net;
using PokeFight.Core.Teams;
using PokeFight.Server.Lobby;
using PokeFight.Server.Simulation;
using Xunit;
using static PokeFight.Tests.SkillFixture;

namespace PokeFight.Tests;

public class DoublesTests
{
    private static BattleWorld Field(bool four = false)
    {
        var w = new BattleWorld(Data);
        TeamMember[] team = [new(Build(), "earthquake", "fakeout", "protect", "thunderbolt"), new(Build("scizor"), "helpinghand", "wideguard", "followme", "aurasphere"), new(Build("pikachu"), "discharge"), new(Build("greninja"), "surf"), new(Build(), "protect"), new(Build(), "protect")];
        w.BeginPreview(Enumerable.Repeat(team, four ? 4 : 2).ToArray(), 4);
        for (int i = 0; i < w.Players; i++) Assert.True(w.ConfirmTeam(i, four ? [0, 1] : [0, 1, 2, 3]));
        return w;
    }
    [Fact]
    public void SelectionPreservesPickOrderAndTwoIndependentReserves()
    {
        var w = Field();
        Assert.Equal([0, 1, 2, 3], w.Teams[0].Order);
        Assert.Equal([0, 2], w.Teams[2].ActiveSlots);
        Assert.Equal(4, w.Alive(0));
        Assert.Same(w.Teams[0].Bag, w.Teams[2].Bag);
        Assert.Same(w.Teams[0].Hazards, w.Teams[2].Hazards);
        Assert.Equal("scizor", w.Units[2].Build.Species.Id);
        w.Step(new FrameInput(PartnerLead: true, SwitchTo: 1)); w.Run(42);
        Assert.Equal("greninja", w.Units[2].Build.Species.Id);
        Assert.Equal("pikachu", w.Teams[0].Members[1].Build.Species.Id);
    }
    [Fact]
    public void ControlTransfersInSameFrameAndCommandsTakePrecedence()
    {
        var w = Field();
        w.Step(new FrameInput(X: 1000, PartnerLead: true, PartnerSkill: 2, Stance: PartnerStance.FocusLeaderTarget));
        Assert.Equal(2, w.Controlled(0)); Assert.True(w.Units[2].Position.X > -3400);
        Assert.Equal("protect", w.Units[0].Skills.Cast?.Move.Id);
        Assert.Equal(PartnerStance.FocusLeaderTarget, w.Partner(0).Stance);
        w.Step(new FrameInput(PartnerLead: true, PartnerSkill: 3));
        Assert.Equal(3, w.Partner(0).Pending?.Slot);
        for (int i = 0; i < 31; i++) w.Step(new FrameInput(PartnerLead: true));
        Assert.Equal("thunderbolt", w.Units[0].Skills.Cast?.Move.Id);
        Assert.Null(w.Partner(0).Pending);
    }
    [Fact]
    public void PartnerJumpsFriendlyWaveAfterHelpingHand()
    {
        var w = Field(); w.Step(new FrameInput(PartnerSkill: 0)); w.Run(5);
        Assert.True(w.Units[0].HelpingTicks > 0);
        w.Step(new FrameInput(Skill: 0)); bool jump = false;
        for (int i = 0; i < 62; i++) { w.Step(); jump |= w.Units[2].IsJumping; }
        Assert.True(jump); Assert.Equal(w.Units[2].MaxHp, w.Units[2].Hp);
    }
    [Fact]
    public void IndependentPlayersIgnorePartnerOrdersAndHaveSeparateResources()
    {
        var w = Field(true);
        Assert.NotSame(w.Teams[0].Bag, w.Teams[2].Bag);
        Assert.Same(w.Teams[0].Hazards, w.Teams[2].Hazards);
        w.Step([new(X: 900, PartnerLead: true, PartnerSkill: 1, GimmickTrigger: Gimmick.Dynamax), default, new(X: -900), default]);
        Assert.Equal(0, w.Controlled(0)); Assert.Equal(2, w.Controlled(2));
        Assert.True(w.Units[0].Position.X > w.Units[2].Position.X);
        Assert.Null(w.Units[2].Skills.Cast);
        Assert.True(w.CanActivate(2, Gimmick.Dynamax));
        var idle = w.Units[3].Position; w.Run(150); Assert.Equal(idle, w.Units[3].Position);
    }
    [Fact]
    public void ExhaustedLaneDoesNotEndMatchOrRestartFaintPause()
    {
        var w = Field(true);
        void KnockOut(int slot) => w.Step([], [new(1, slot, "tackle", new(PowerOverride: 65000))]);
        KnockOut(2); Assert.Equal(BattlePhase.FaintSwitchPause, w.Phase);
        w.Run(240); KnockOut(2); w.Run(3);
        Assert.Equal(2, w.Alive(0)); Assert.Equal(BattlePhase.Active, w.Phase);
        KnockOut(0); w.Run(240); KnockOut(0);
        Assert.Equal(BattlePhase.Finished, w.Phase); Assert.Equal(1, w.Winner);
    }
    [Fact]
    public void LastSurvivorTakesOverWithoutAnExtraPause()
    {
        var w = Field();
        void KnockOut() => w.Step([], [new(1, 0, "tackle", new(PowerOverride: 65000))]);
        KnockOut(); w.Run(240); KnockOut();
        Assert.Equal(BattlePhase.Active, w.Phase); Assert.Equal(2, w.Controlled(0));
        int x = w.Units[2].Position.X;
        w.Step(new FrameInput(X: 1000)); Assert.True(w.Units[2].Position.X > x);
    }
    [Fact]
    public void StanceAndControlPersistThroughMissingSamples()
    {
        var w = Field(); w.Step(new FrameInput(PartnerLead: true, Stance: PartnerStance.DefensiveDodge));
        w.Run(20); Assert.Equal(2, w.Controlled(0)); Assert.Equal(PartnerStance.DefensiveDodge, w.Partner(0).Stance);
    }
    [Fact]
    public void OneTrainerSharesBagCooldownAndGimmicksAcrossControlChanges()
    {
        var w = new BattleWorld(Data);
        TeamMember[] roster = Enumerable.Repeat(new TeamMember(Build(), "protect"), 6).ToArray();
        w.BeginPreview(roster, roster, 4); Assert.True(w.ConfigureBag(0, [TrainerItem.XAttack]));
        w.ConfirmTeam(0, [0, 1, 2, 3]); w.ConfirmTeam(1, [0, 1, 2, 3]);
        w.Step(new FrameInput(GimmickTrigger: Gimmick.Dynamax));
        Assert.False(w.CanActivate(2, Gimmick.Dynamax));
        w.Step(new FrameInput(PartnerLead: true, ItemSlot: 0));
        w.Step(new FrameInput(PartnerLead: false)); w.Run(46);
        Assert.Equal(2, w.Units[2].Build.Stages.Atk); Assert.Equal(0, w.Units[0].Build.Stages.Atk);
        Assert.Equal(720, w.Teams[0].Bag.Cooldown); w.Run(10); Assert.Equal(710, w.Teams[2].Bag.Cooldown);
    }
    [Fact]
    public void HelpingHandBoostsEveryVictimOfOneSpreadCast()
    {
        var w = new BattleWorld(Data); w.RegisterHook(new FixedRoll());
        var source = w.Spawn(Build(), team: 0, moves: ["surf"]); w.Spawn(Build(), 1000, team: 0, moves: ["helpinghand"]);
        w.Spawn(Build(), 3000, team: 1); w.Spawn(Build(), -3000, team: 1);
        w.Step([new(Skill: 0), new(Skill: 0)]); w.Run(50);
        Assert.Equal(0, source.HelpingTicks);
        foreach (var t in w.Units.Skip(1)) Assert.Equal(new DamageFormula(Data).Calculate(source.Build, t.Build, Data.Moves["surf"], new(100, false, 3, PowerOverride: 135)), t.MaxHp - t.Hp);
    }
    [Theory]
    [InlineData("rockslide")]
    [InlineData("heatwave")]
    [InlineData("muddywater")]
    public void EnemyAreaDoesNotHitAlly(string id)
    {
        var w = new BattleWorld(Data); w.RegisterHook(new FixedRoll());
        var source = w.Spawn(Build(), team: 0, moves: [id]); var partner = w.Spawn(Build(), 1000, team: 0);
        w.Spawn(Build(), 3000, team: 1); w.Spawn(Build(), -3000, team: 1);
        w.Step(new FrameInput(Skill: 0)); w.Run(55);
        Assert.Equal(partner.MaxHp, partner.Hp);
        foreach (var t in w.Units.Skip(2)) Assert.Equal(new DamageFormula(Data).Calculate(source.Build, t.Build, Data.Moves[id], new(100, false, 2)), t.MaxHp - t.Hp);
    }
    [Fact]
    public void RejectsUnknownPartnerActions()
    {
        var bytes = BattlePackets.Inputs([new(1, new(PartnerSkill: 3, Stance: PartnerStance.FocusLeaderTarget, PartnerLead: true))]);
        bytes[^1] = 24; Assert.Throws<InvalidDataException>(() => BattlePackets.ReadInputs(bytes));
        bytes[^1] = 160; Assert.Throws<InvalidDataException>(() => BattlePackets.ReadInputs(bytes));
    }
    private sealed class FixedRoll : IBattleEventHook
    {
        public int Priority => 400;
        public void OnBeforeHit(BattleWorld w, HitEvent hit) => hit.Context = hit.Context with { Roll = 100, Critical = false };
    }
    [Theory]
    [InlineData("surf", "waterabsorb")]
    [InlineData("discharge", "voltabsorb")]
    [InlineData("earthquake", "levitate")]
    public void OnlyDamageableTargetsCountForSpread(string move, string ability)
    {
        int Cast(string trait)
        {
            var w = new BattleWorld(Data); w.RegisterHook(new FixedRoll());
            var source = w.Spawn(Build(), team: 0, moves: [move]);
            var target = w.Spawn(Build(), 2000, team: 1);
            var ally = w.Spawn(Build() with { Ability = trait }, -2000, team: 0);
            w.Step([], [new(1, 2, "tackle")]); int hp = ally.Hp;
            w.Step(new FrameInput(Skill: 0)); w.Run(64);
            if (trait == "") Assert.True(ally.Hp < hp);
            else if (trait == "levitate") Assert.Equal(hp, ally.Hp);
            else Assert.True(ally.Hp > hp);
            int damage = target.MaxHp - target.Hp;
            Assert.Equal(new DamageFormula(Data).Calculate(source.Build, target.Build, Data.Moves[move], new(100, false, trait == "" ? 2 : 1)), damage);
            return damage;
        }
        Assert.True(Cast(ability) > Cast(""));
    }
    [Theory]
    [InlineData("wideguard", "surf", "fakeout")]
    [InlineData("quickguard", "fakeout", "surf")]
    public void TeamGuardProtectsBothForNinetyFrames(string guard, string blocked, string allowed)
    {
        var w = new BattleWorld(Data); var u = w.Spawn(Build(), team: 0, moves: [guard]);
        var v = w.Spawn(Build(), 2000, team: 0); w.Spawn(Build(), 3000, team: 1);
        w.Step(new FrameInput(Skill: 0)); w.Run(8);
        Assert.Equal(90, w.Side(0).QuickGuard + w.Side(0).WideGuard);
        w.Run(88); w.Step([], [new(2, 0, blocked), new(2, 1, blocked)]);
        Assert.Equal(u.MaxHp, u.Hp); Assert.Equal(v.MaxHp, v.Hp);
        w.Step([], [new(2, 0, blocked), new(2, 1, allowed)]); Assert.True(u.Hp < u.MaxHp && v.Hp < v.MaxHp);
    }
    [Theory]
    [InlineData("followme", "aurasphere", "snorlax", true)]
    [InlineData("followme", "thunderbolt", "snorlax", true)]
    [InlineData("ragepowder", "thunderbolt", "snorlax", true)]
    [InlineData("ragepowder", "aurasphere", "bulbasaur", false)]
    public void RedirectAffectsAimAndAutoLock(string lure, string attack, string species, bool redirect)
    {
        var w = new BattleWorld(Data); w.Spawn(Build(species), team: 0, moves: [attack]);
        var target = w.Spawn(Build(), 4000, team: 1); var bait = w.Spawn(Build(), 0, 4000, 1, lure);
        w.Step([default, default, new(Skill: 0)]); w.Run(15);
        Assert.InRange(bait.Skills.FollowMeTicks, 165, 180);
        w.Step(new FrameInput(Skill: 0, Aim: new(4000, 0))); Assert.Equal(redirect, w.Units[0].Skills.Cast!.Wheel.Z > .9);
        w.Run(75); Assert.Equal(redirect, bait.Hp < bait.MaxHp); Assert.Equal(!redirect, target.Hp < target.MaxHp);
        w.Run(110); Assert.Equal(0, bait.Skills.FollowMeTicks);
    }
    [Fact]
    public void HelpingHandSurvivesImmunityThenBoostsExactlyOneAttack()
    {
        var w = new BattleWorld(Data); var source = w.Spawn(Build(), team: 0); w.Spawn(Build(), 1000, team: 0, moves: ["helpinghand"]);
        var t = w.Spawn(Build(), 3000, team: 1); w.Spawn(Build("gengar"), 2000, team: 1);
        w.Step([default, new(Skill: 0)]); w.Run(3); Assert.Equal(240, source.HelpingTicks);
        w.Step([], [new(0, 3, "tackle")]); Assert.Equal(239, source.HelpingTicks);
        var hit = new HitRequest(0, 2, "tackle", new(100, false)); w.Step([], [hit]);
        Assert.Equal(new DamageFormula(Data).Calculate(source.Build, t.Build, Data.Moves["tackle"], new(100, false, PowerOverride: 60)), t.MaxHp - t.Hp);
        Assert.Equal(0, source.HelpingTicks); int hp = t.Hp; w.Step([], [hit]); Assert.True(hp - t.Hp < t.MaxHp - hp);
    }
    [Fact]
    public void FakeOutInterruptsChargeAndExpiresFiveSecondsAfterEntry()
    {
        var w = new BattleWorld(Data); var attacker = w.Spawn(Build(), moves: ["fakeout"]); var target = w.Spawn(Build(), 3000, moves: ["earthquake"]);
        Assert.Equal(3, attacker.Skills.Moves[0].Priority);
        w.Step([new(Skill: 0), new(Skill: 0)]); w.Run(8); Assert.Equal(48, target.Skills.StunTicks); Assert.Null(target.Skills.Cast);
        w.Run(400); w.Step(new FrameInput(Skill: 0)); Assert.Null(attacker.Skills.Cast);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SnapshotRoundTripIncludesBothPartnersAndTrainerInputs(bool four)
    {
        var w = Field(four); var frame = new FrameInput[w.Players];
        frame[^1] = new(Skill: 3, PartnerLead: true, PartnerSkill: 3, Stance: PartnerStance.FocusLeaderTarget, ItemTarget: 5);
        var delay = four ? new Rewind(4, 5, 6, 7) : new Rewind(4, 5);
        w.Step(frame, rewind: delay);
        Notice notice = new("frames", Frames: [frame], Delays: [delay], State: MatchState.Read(w), Events: [w.Events.ToArray()]);
        var decoded = BattlePackets.ReadSnapshot(BattlePackets.Snapshot(notice));
        Assert.Equal(notice.State, decoded.State); Assert.Equal(frame, decoded.Frames!.Single()); Assert.Equal(delay, decoded.Delays!.Single());
        Assert.Equal(UnitState.Read(w, 2), decoded.State!.LeftPartner);
    }
    [Fact]
    public void QuickQueuesAreSeparateAndLeavingReleasesAllSeats()
    {
        var lobby = new MatchLobby(Data, NullLogger<MatchLobby>.Instance);
        var logs = Enumerable.Range(0, 5).Select(_ => new List<Notice>()).ToArray(); var players = logs.Select(log => new Player(log.Add)).ToArray();
        Command quick = new("quick", Showdown.Starter, [], new(4, FourPlayers: true));
        lobby.Receive(players[4], quick with { Rules = new(4) });
        foreach (var p in players.Take(4)) lobby.Receive(p, quick);
        Assert.Equal("waiting", logs[4].Single().Kind);
        Assert.Equal([0, 2, 1, 3], logs.Take(4).Select(l => l.Last().Side));
        Assert.All(logs.Take(4), log => { Assert.Equal(3, log.Last().Ally!.Length); Assert.Equal(6, log.Last().Opponent!.Length); });
        lobby.Receive(players[2], new("pick", Picks: [0, 3], Confirm: true)); Assert.Equal("error", logs[2].Last().Kind);
        lobby.Leave(players[2]); Assert.Equal("left", logs[0].Last().Kind); Assert.Equal("left", logs[3].Last().Kind);
        lobby.Receive(players[1], quick with { Rules = new(4) }); Assert.Equal("preview", logs[4].Last().Kind);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TimeoutFillsMissingPicksAndReconstructsAllSlots(bool four)
    {
        RoomRules rules = new(4, FourPlayers: four); var team = new Showdown(Data).Import(Showdown.Starter);
        var setup = new MatchSetup(rules, 42, Enumerable.Repeat(team, rules.Players).ToArray(), Enumerable.Repeat(Array.Empty<TrainerItem>(), rules.Players).ToArray());
        Notice? start = null; var game = new Match(Data, setup, (_, n) => { if (n.Kind == "start") start = n; });
        game.Receive(0, new("pick", Picks: [2])); for (int i = 0; i < BattleWorld.PreviewTicks; i++) game.Step();
        Assert.Equal(rules.Players, start!.Start!.Picks.Length); Assert.Equal(2, start.Start.Picks[0][0]);
        Assert.Equal(start.State, MatchState.Read(start.Start.Begin(Data)));
    }
}
