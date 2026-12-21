using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Formulas;
using PokeFight.Core.Net;
using PokeFight.Core.Replay;
using PokeFight.Core.Teams;
using Xunit;
using static PokeFight.Tests.SkillFixture;

namespace PokeFight.Tests;

public class PowerMoveTests
{
    private static readonly FrameInput Max = new(GimmickTrigger: Gimmick.Dynamax);
    private static readonly FrameInput Z = new(GimmickTrigger: Gimmick.ZMove);
    private static readonly FrameInput Mega = new(GimmickTrigger: Gimmick.Mega);
    private static readonly FrameInput Tera = new(GimmickTrigger: Gimmick.Terastallize);

    private static MatchStart Start()
    {
        var team = new Showdown(Data).Import(Showdown.Starter);
        team[0] = team[0] with { Item = "electriumz" };
        team[1] = team[1] with { Item = "scizorite" };
        team[5] = team[5] with { Gigantamax = true };
        return new(new(new(Gimmicks: GimmickRuleSet.FreeForAll), 42, [team, team], [[], []]), [[0, 1, 5], [5, 0, 1]], 0);
    }

    [Fact]
    public void MaxLastsExactly1080ActiveStepsAndPreservesFractionalHealth()
    {
        var w = new BattleWorld(Data);
        var a = w.Spawn(Build(), moves: ["protect", "earthquake", "thunderbolt", "tackle"]);
        w.Spawn(Build(), 4000);
        var original = a.Skills.Moves;
        int max = a.MaxHp;
        w.Step([], [new(1, 0, "tackle", new(100, false))]);
        int hp = a.Hp;
        w.Step(Max);
        Assert.Equal((max * 2, hp * 2, 910), (a.MaxHp, a.Hp, a.Radius));
        Assert.Equal(["maxguard", "maxquake", "maxlightning", "maxstrike"], a.Skills.Moves.Select(m => m.Id));
        Assert.Equal((130, "Special"), (a.Skills.Moves[2].Base.BasePower, a.Skills.Moves[2].Base.Category));
        w.Pause(BattlePhase.FaintSwitchPause, 30); w.Run(30);
        Assert.Equal(1079, a.DynamaxTicks);
        w.Step([], [new(1, 0, "tackle", new(100, false))]);
        int remaining = a.Hp;
        w.Run(1077);
        Assert.True(a.IsDynamaxed);
        w.Step();
        Assert.Equal((max, (remaining + 1) / 2, 350), (a.MaxHp, a.Hp, a.Radius));
        Assert.Same(original, a.Skills.Moves);
        Assert.False(w.CanActivate(0, Gimmick.Dynamax));
    }

    [Fact]
    public void ManualSwitchRestoresMovesAndTicksOriginalCooldownWhileMaxed()
    {
        var w = Start().Begin(Data); var u = w.Units[0];
        w.Step(new FrameInput(Skill: 3)); w.Run(25);
        int cd = u.Skills.Cooldown(3);
        Assert.True(cd > 100);
        w.Step(Max); Assert.Equal(0, u.Skills.Cooldown(3));
        w.Step(new FrameInput(SwitchTo: 1)); w.Run(41);
        Assert.False(u.IsDynamaxed);
        Assert.Same(u, w.Teams[0].Members[1]);
        Assert.Equal("protect", u.Skills.Moves[3].Id);
        Assert.Equal(cd - 43, u.Skills.Cooldown(3));
        Assert.False(w.CanActivate(0, Gimmick.Dynamax));
        Assert.True(w.CanActivate(0, Gimmick.Mega));
    }

    [Fact]
    public void FaintEndsMaxAndLeavesOpposingBudgetAvailable()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(), moves: ["surf"]); w.Spawn(Build(), 4000);
        w.Step(Max with { Skill = 0, Hold = true }); w.Run(1);
        w.Step([], [new(1, 0, "tackle", new(100, false, PowerOverride: 6000))]);
        Assert.Equal(0, u.Hp); Assert.False(u.IsDynamaxed); Assert.Null(u.Skills.Cast);
        w.Step([default, Max]); Assert.True(w.Units[1].IsDynamaxed);
    }

    [Fact]
    public void TimeoutCancelsHeldMoveAndRestoresNormalSlots()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(), moves: ["surf"]);
        w.Step(Max with { Skill = 0, Hold = true });
        for (int n = 1; n < 1079; n++) w.Step(new FrameInput(Hold: true));
        Assert.Equal("maxgeyser", u.Skills.Cast?.Move.Id);
        w.Step(new FrameInput(Hold: true));
        Assert.Null(u.Skills.Cast);
        Assert.Equal("surf", u.Skills.Moves[0].Id);
        Assert.Equal(0, u.Skills.Cooldown(0));
        Assert.Contains(w.Events, e => e.Action == "max_end");
    }

    [Fact]
    public void GiantBodyClampsToWallAndExtendsHitRange()
    {
        var w = new BattleWorld(Data, new Arena(14000));
        w.Spawn(Build(), 800, moves: ["tackle"]);
        var t = w.Spawn(Build(), 13650);
        var small = w.Spawn(Build(), 13090);
        w.Step([Max with { Skill = 0 }, Max]); w.Run(65);
        Assert.Equal(13090, t.Position.X);
        Assert.True(t.Hp < t.MaxHp);
        Assert.Equal(small.MaxHp, small.Hp);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyOrdinaryDefenderFlinchesAndIsPushed(bool giant)
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build()); var t = w.Spawn(Build(), 3000);
        w.Step([default, giant ? Max : default], [new(0, 1, "fakeout"), new(0, 1, "extremespeed")]);
        Assert.Equal(giant ? 0 : 24, t.Skills.StunTicks);
        Assert.Equal(giant ? 3000 : 3300, t.Position.X);
    }

    [Fact]
    public void CannotDynamaxAndOneReservationPerTeam()
    {
        var w = new BattleWorld(Data, gimmicks: new(1));
        var a = w.Spawn(Build() with { Item = "normaliumz" }, team: 0, moves: ["splash"]);
        var b = w.Spawn(Build() with { Item = "normaliumz" }, team: 0, moves: ["splash"]);
        w.Spawn(Build("zacian"), team: 1);
        w.Step([Z with { Skill = 0, Hold = true }, Z, Max]);
        Assert.True(a.ZReady); Assert.False(b.ZReady); Assert.False(w.Units[2].IsDynamaxed);
        w.Step([new(Hold: true), Tera]); w.Run(60);
        Assert.False(a.ZReady); Assert.Null(a.Skills.Cast);
        Assert.Equal(Gimmick.Terastallize, w.Gimmicks.Used(0));
        Assert.Equal(Gimmick.None, w.Gimmicks.Used(1));
    }

    [Fact]
    public void BellyDrumHealsBeforeCostAndEeveeReceivesItsSignatureBoost()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build() with { Item = "normaliumz" }, moves: ["bellydrum"]);
        var e = w.Spawn(Build("eevee") with { Item = "eeviumz" }, moves: ["lastresort"]);
        w.Step([], [new(1, 0, "tackle", new(100, false))]); Assert.True(u.Hp < u.MaxHp);
        w.Step([Z with { Skill = 0 }, Z with { Skill = 0 }]); w.Run(80);
        Assert.Equal(6, u.Build.Stages.Atk); Assert.Equal((u.MaxHp + 1) / 2, u.Hp);
        Assert.Equal(new StatStages(2, 2, 2, 2, 2), e.Build.Stages);
    }

    [Fact]
    public void GmaxWildfireHasFourPulsesInsteadOfStartingSun()
    {
        var w = new BattleWorld(Data, durabilityPercent: 1000);
        w.Spawn(Build("charizard") with { Gigantamax = true }, moves: ["flamethrower"]);
        var t = w.Spawn(Build(), 5000);
        w.Step(Max with { Skill = 0 }); w.Run(60);
        Assert.Equal(Weather.Clear, w.Weather);
        int hp = t.Hp; w.Run(1800);
        Assert.Equal(hp - 4 * (t.MaxHp / 6), t.Hp);
    }

    [Fact]
    public void GravitasGroundsFlyingTargetsAndExpires()
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build("orbeetle") with { Gigantamax = true }, moves: ["psychic"]);
        var t = w.Spawn(Build("charizard"), 5000);
        w.Step(Max with { Skill = 0 }); w.Run(60);
        Assert.False(t.IsAirborne); int hp = t.Hp;
        w.Step([default, new(Jump: true)], [new(0, 1, "earthquake")]);
        Assert.False(t.IsAirborne); Assert.True(t.Hp < hp);
        w.Run(w.GravityTicks); Assert.True(t.IsAirborne);
    }

    [Fact]
    public void FullReplayRestoresPowerStateAndWinner()
    {
        var start = Start();
        var enemies = new Showdown(Data).Import(string.Join("\n\n", Enumerable.Repeat("Shedinja @ Ghostium Z\nAbility: Wonder Guard\n- Shadow Ball", 6)));
        start.Setup.Teams[1] = enemies;
        start = start with { Setup = start.Setup with { Rules = start.Setup.Rules with { Weather = Weather.Sandstorm } } };
        var w = start.Begin(Data);
        var recorder = new ReplayRecorder(start, 0);
        while (w.Phase != BattlePhase.Finished && w.Tick < 1400)
        {
            FrameInput[] pair = w.Tick == 0 ? [Z with { Skill = 0 }, Max] : [default, default];
            w.Step(pair); recorder.Append(w, pair, default);
        }
        using var file = new MemoryStream(); recorder.Save(file); file.Position = 0;
        using var player = new ReplayPlayer(file, Data);
        Assert.True(player.Step()); Assert.True(player.World.Units[0].ZReady); Assert.True(player.World.Units[1].IsDynamaxed);
        while (player.Step()) { }
        Assert.Equal(Gimmick.ZMove, player.World.Gimmicks.Used(0));
        Assert.Equal(Gimmick.Dynamax, player.World.Gimmicks.Used(1));
        Assert.Equal(0, player.World.Winner);
        Assert.Equal(MatchState.Read(w), MatchState.Read(player.World));
    }

    [Fact]
    public void AllCrystalsAndGigantamaxMappingsHaveValidMoves()
    {
        var crystals = Data.Items.Values.Where(i => i.ZMove != null).ToArray();
        Assert.Equal(35, crystals.Length);
        foreach (var crystal in crystals)
        {
            var w = new BattleWorld(Data);
            var move = crystal.ZFrom ?? Data.Moves.Values.First(m => m.Base.Type == crystal.ZType && Data.Upgrades.GetValueOrDefault(m.Id)?.ZPower > 0).Id;
            var u = w.Spawn(Build(crystal.ZFrom == null ? "mew" : crystal.ZUsers[0]) with { Item = crystal.Id }, moves: [move]);
            w.Step(Z);
            Assert.Equal(crystal.ZMove, u.Skills.Moves[0].Id);
            Assert.True(u.Skills.Moves[0].ZPowered);
            var target = w.Spawn(Build("mew"), 4000);
            w.Step(new FrameInput(Skill: 0)); w.Run(90);
            Assert.Equal(Gimmick.ZMove, w.Gimmicks.Used(0));
            Assert.Equal(move, u.Skills.Moves[0].Id);
            if (crystal.Id != "eeviumz") Assert.True(target.Hp < target.MaxHp, crystal.Id);
        }
        var forms = Data.Species.Values.Where(s => s.GmaxMove != null).ToArray();
        Assert.Equal(33, forms.Select(s => s.GmaxMove).Distinct().Count());
        foreach (var form in forms)
        {
            var w = new BattleWorld(Data);
            var type = Data.Moves[form.GmaxMove!].Base.Type;
            var move = Data.Moves.Values.First(m => m.Base.Type == type && Data.Upgrades.GetValueOrDefault(m.Id)?.MaxPower > 0);
            var u = w.Spawn(Build(form.Id) with { Gigantamax = true }, moves: [move.Id]);
            w.Step(Max);
            Assert.True(u.IsGigantamax);
            Assert.Equal(form.GmaxMove, u.Skills.Moves[0].Id);
            Assert.Equal(move.Base.Category, u.Skills.Moves[0].Base.Category);
            var target = w.Spawn(Build("mew"), 4000);
            w.Step(new FrameInput(Skill: 0)); w.Run(90);
            Assert.True(target.Hp < target.MaxHp, form.GmaxMove);
        }
    }

    [Theory]
    [InlineData("electriumz", "absol", "icebeam")]
    [InlineData("pikaniumz", "pikachu", "thunderbolt")]
    [InlineData("pikaniumz", "mew", "volttackle")]
    [InlineData("leftovers", "pikachu", "thunderbolt")]
    public void BadCrystalMoveOrUserCannotArm(string item, string species, string move)
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(species) with { Item = item }, moves: [move]); w.Step(Z);
        Assert.False(u.ZReady); Assert.Equal(Gimmick.None, w.Gimmicks.Used(0));
    }

    [Fact]
    public void ZOnlyConsumesOnMatchingReleaseAndUsesOriginalSlotCooldown()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build("pikachu") with { Item = "electriumz" }, moves: ["tackle", "thunderbolt"]);
        w.Spawn(Build(), 4500);
        w.Step(Z); Assert.True(u.ZReady); w.Step(Z); Assert.False(u.ZReady);
        w.Step(Z with { Skill = 0 }); w.Run(70);
        Assert.True(u.ZReady); Assert.Equal(Gimmick.None, w.Gimmicks.Used(0));
        Assert.Equal((175, "Special"), (u.Skills.Moves[1].Base.BasePower, u.Skills.Moves[1].Base.Category));
        w.Step(new FrameInput(Skill: 1)); w.Step(new FrameInput(Dodge: true)); w.Run(15);
        Assert.True(u.ZReady); Assert.Equal(Gimmick.None, w.Gimmicks.Used(0));
        w.Step(new FrameInput(Skill: 1)); w.Run(40);
        Assert.Equal(Gimmick.ZMove, w.Gimmicks.Used(0));
        Assert.Equal("thunderbolt", u.Skills.Moves[1].Id);
        Assert.InRange(u.Skills.Cooldown(1), 1, (int)Math.Ceiling(Data.Moves["thunderbolt"].CooldownSec * 60));
        w.Run(50); w.Step(Z); Assert.False(u.ZReady);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ActualPoweredHitsDealOneQuarterThroughProtectAndZeroThroughMaxGuard(bool z)
    {
        int Damage(FrameInput defense)
        {
            var w = new BattleWorld(Data, seed: 83);
            w.Spawn(Build("pikachu") with { Item = "electriumz" }, moves: ["thunderbolt"]);
            var u = w.Spawn(Build(), 4000, moves: ["protect"]);
            w.Step([(z ? Z : Max) with { Skill = 0 }, defense]); w.Run(44);
            return u.MaxHp - u.Hp;
        }
        int damage = Damage(default);
        Assert.True(damage > 20);
        Assert.InRange(Damage(new(Skill: 0)) * 4, damage - 2, damage + 2);
        Assert.Equal(0, Damage(Max with { Skill = 0 }));
    }

    [Theory]
    [InlineData("celebrate", 1, 1)]
    [InlineData("splash", 3, 0)]
    [InlineData("swordsdance", 2, 0)]
    public void StatusZAppliesBonusAndOriginalEffect(string move, int atk, int def)
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build() with { Item = "normaliumz", Stages = new(Atk: move == "swordsdance" ? -3 : 0) }, moves: [move]);
        w.Step(Z with { Skill = 0 }); w.Run(60);
        Assert.Equal((atk, def), (u.Build.Stages.Atk, u.Build.Stages.Def));
        Assert.Equal(Gimmick.ZMove, w.Gimmicks.Used(0));
    }

    [Fact]
    public void MaxEffectsAndSharedCooldownAreAppliedOnHits()
    {
        var w = new BattleWorld(Data, durabilityPercent: 1000);
        var u = w.Spawn(Build(), moves: ["flamethrower", "thunderbolt", "fly", "tackle"]);
        var t = w.Spawn(Build(), 5000);
        w.Step(Max with { Skill = 0 }); w.Run(49);
        Assert.Equal(Weather.Sun, w.Weather);
        Assert.All(Enumerable.Range(0, 4), i => Assert.Equal(u.Skills.Cooldown(0), u.Skills.Cooldown(i)));
        w.Step(new FrameInput(Skill: 1)); Assert.Null(u.Skills.Cast);
        for (int slot = 1; slot <= 3; slot++)
        {
            w.Run(u.Skills.Cooldown(0)); w.Step(new FrameInput(Skill: slot)); w.Run(49);
        }
        Assert.Equal(Terrain.Electric, w.Terrain);
        Assert.Equal(1, u.Build.Stages.Spe); Assert.Equal(-1, t.Build.Stages.Spe);
    }

    [Theory]
    [InlineData(Gimmick.None)]
    [InlineData(Gimmick.Dynamax)]
    [InlineData(Gimmick.ZMove)]
    [InlineData(Gimmick.Dynamax | Gimmick.ZMove)]
    public void AllowedMaskAndOneUseLimitAreCheckedAtRelease(Gimmick allowed)
    {
        var w = new BattleWorld(Data, gimmicks: new(1, allowed));
        var u = w.Spawn(Build() with { Item = "normaliumz" }, moves: ["splash"]);
        w.Step(Z with { Skill = 0 }); w.Run(75); w.Step(Max);
        Assert.Equal((allowed & Gimmick.ZMove) != 0 ? Gimmick.ZMove : allowed, w.Gimmicks.Used(0));
        Assert.Equal(allowed == Gimmick.Dynamax, u.IsDynamaxed);
    }

    [Fact]
    public void TeraChangesMaxBlastWithoutResettingTheClock()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build("charizard") with { PlannedTera = "Fire", Gigantamax = true }, moves: ["terablast"]);
        w.Step(Max with { Skill = 0 }); w.Run(70);
        Assert.Equal("maxstrike", u.Skills.Moves[0].Id);
        int cooldown = u.Skills.Cooldown(0);
        w.Step(Tera);
        Assert.Equal("gmaxwildfire", u.Skills.Moves[0].Id);
        Assert.Equal(cooldown - 1, u.Skills.Cooldown(0));
        Assert.Equal(BattleWorld.DynamaxDuration - 72, u.DynamaxTicks);
    }

    [Theory]
    [InlineData("urshifu", "wickedblow")]
    [InlineData("urshifurapidstrike", "surgingstrikes")]
    public void UrshifuSignatureMovesBreakThroughMaxGuard(string species, string move)
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build(species) with { Gigantamax = true }, moves: [move]);
        var target = w.Spawn(Build(), 4000, moves: ["protect"]);
        w.Step([Max with { Skill = 0 }, Max with { Skill = 0 }]); w.Run(48);
        Assert.True(target.Skills.MaxGuard);
        Assert.True(target.Hp < target.MaxHp);
    }

    [Fact]
    public void CompetitiveCapAndAllFourWithIndependentTeamBudgets()
    {
        foreach (var rules in new[] { new GimmickRuleSet(), GimmickRuleSet.FreeForAll })
        {
            var w = new BattleWorld(Data, gimmicks: rules);
            w.Spawn(Build("charizard") with { Item = "charizarditex" }, team: 0);
            w.Spawn(Build() with { Item = "normaliumz" }, team: 0, moves: ["splash"]);
            w.Spawn(Build(), team: 1);
            w.Step(Mega); Assert.False(w.CanActivate(0, Gimmick.Dynamax));
            w.Step(Tera); w.Step([default, Z with { Skill = 0 }]); w.Run(50);
            w.Step([default, Max, Max]);
            Assert.Equal(rules.MaxGimmicksPerPlayer == 4 ? GimmickRuleSet.All : Gimmick.Mega | Gimmick.Terastallize, w.Gimmicks.Used(0));
            Assert.Equal(Gimmick.Dynamax, w.Gimmicks.Used(1));
        }
    }

    [Fact]
    public void GigantamaxTeamTextAndWireStateRoundTrip()
    {
        var start = Start(); var codec = new Showdown(Data);
        var text = codec.Export(start.Setup.Teams[0]);
        Assert.True(codec.Import(text)[5].Gigantamax);
        Assert.Throws<FormatException>(() => codec.Import(text.Replace("Charizard @", "Charizard-Gmax @")));
        Assert.Throws<FormatException>(() => codec.Import(text.Replace("Absol @ Absolite", "Absol").Replace("Ability: Pressure", "Gigantamax: Yes\nAbility: Pressure")));
        var world = start.Begin(Data); world.Step([Z, Max]);
        Notice snapshot = new("frames", Frames: [[Z, Max]], Events: [world.Events.ToArray()], Delays: [default], State: MatchState.Read(world));
        var copy = BattlePackets.ReadSnapshot(BattlePackets.Snapshot(snapshot));
        Assert.Equal(snapshot.State, copy.State);
        Assert.Equal(snapshot.Frames![0], copy.Frames![0]);
        Assert.True(copy.State!.Right.Gigantamax && copy.State.Left.ZReady);
        Assert.Equal("gmaxwildfire", world.Units[1].Skills.Moves[0].Id);
    }
}
