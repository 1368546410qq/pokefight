using PokeFight.Core.Combat;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;
using PokeFight.Core.Net;
using PokeFight.Core.Replay;
using PokeFight.Core.Teams;
using PokeFight.Server.Simulation;
using Xunit;
using static PokeFight.Tests.SkillFixture;

namespace PokeFight.Tests;

public class GimmickTests
{
    private static readonly FrameInput Mega = new(GimmickTrigger: Gimmick.Mega);
    private static readonly FrameInput Tera = new(GimmickTrigger: Gimmick.Terastallize);
    private const Gimmick Both = Gimmick.Mega | Gimmick.Terastallize;
    private static MatchStart Start()
    {
        var team = new Showdown(Data).Import(Showdown.Starter);
        team[0] = team[0] with { Item = "absolite", Tera = "Water" };
        team[1] = team[1] with { Item = "scizorite" };
        team[5] = team[5] with { Item = "charizarditey" };
        return new(new(new(), 1234, [team, team], [[TrainerItem.Revive], []]), [[0, 1, 2], [0, 1, 2]], 30);
    }

    [Fact]
    public void EveryStoneResolvesFromItsExactSourceForm()
    {
        var stones = Data.Items.Values.Where(i => i.MegaStone != null).ToArray();
        Assert.Equal(92, stones.Length);
        Assert.Equal(96, stones.Sum(i => i.MegaStone!.Count));
        foreach (var stone in stones)
            foreach (var (from, to) in stone.MegaStone!)
            {
                var w = new BattleWorld(Data);
                var u = w.Spawn(Build(from) with { Item = stone.Id });
                w.Step(Mega);
                Assert.True(u.IsMega);
                Assert.Equal(to, u.Build.Species.Id);
                Assert.Equal(Data.Species[to].Abilities["0"], u.Build.Ability);
                Assert.Equal(Build(to).Stats, u.Build.Stats);
                Assert.Equal(u.MaxHp, u.Build.Stats.Hp * 3);
                Assert.False(w.CanActivate(0, Gimmick.Mega));
            }
    }

    [Fact]
    public void CharizardXRecalculatesWithTrainingAndKeepsDamageStatusAndStages()
    {
        var w = new BattleWorld(Data);
        BaseStats ivs = new(25, 14, 29, 1, 8, 12), evs = new(6, 252, 0, 0, 0, 252);
        Combatant Trained(string id) => new(Data.Species[id], Data.Natures["adamant"], 73, ivs, evs);
        var b = Trained("charizard") with { Ability = "blaze", Item = "charizarditex", Stages = new(Atk: 2), Status = MajorStatus.Burn };
        var u = w.Spawn(b); w.Spawn(Build(), 4000);
        w.Step([], [new(1, 0, "tackle", new(100, false))]);
        int hp = u.Hp;
        Assert.True(hp < u.MaxHp && u.IsAirborne);
        w.Step(Mega);
        Assert.Equal(Trained("charizardmegax").Stats, u.Build.Stats);
        Assert.Equal(hp, u.Hp);
        Assert.Equal(b.Stages, u.Build.Stages);
        Assert.Equal(b.Status, u.Build.Status);
        Assert.Equal("toughclaws", u.Build.Ability);
        Assert.True(u.Build.HasType("Dragon") && !u.IsAirborne);
        Assert.Contains(w.Events, e => e is { Action: "SpriteFormChanged", MoveId: "charizardmegax" });
    }

    [Fact]
    public void CharizardYSetsSunWithoutTriggeringStealthRockAgain()
    {
        var w = (Start() with { Picks = [[5, 1, 0], [0, 1, 2]] }).Begin(Data);
        w.Teams[0].Hazards.Add("stealthrock");
        w.Step(Mega);
        var u = w.Units[0];
        Assert.Equal("charizardmegay", u.Build.Species.Id);
        Assert.Equal("drought", u.Build.Ability);
        Assert.Equal(Weather.Sun, w.Weather);
        Assert.Equal(u.MaxHp, u.Hp);
        int duration = w.WeatherTicks;
        w.Step(Mega);
        Assert.Equal(duration - 1, w.WeatherTicks);
    }

    [Fact]
    public void WrongStoneAndMissingDragonAscentDoNotUnlockMega()
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build("charizard") with { Item = "absolite" });
        w.Spawn(Build("rayquaza"), moves: ["fly"]);
        var dragon = w.Spawn(Build("rayquaza"), moves: ["dragonascent"]);
        w.Step([Mega, Mega, Mega]);
        Assert.Equal(Gimmick.None, w.Gimmicks.Used(0));
        Assert.Equal(Gimmick.None, w.Gimmicks.Used(1));
        Assert.Equal("rayquazamega", dragon.Build.Species.Id);
        Assert.Equal(Weather.StrongWinds, w.Weather);
    }

    [Fact]
    public void PreviewLocksTypesAndRejectsStartingInMegaForm()
    {
        var w = Start().Setup.Preview(Data);
        Assert.False(w.ConfigureTera(0, 0, "Stellar"));
        Assert.True(w.ConfigureTera(0, 0, "Fairy"));
        Assert.True(w.ConfirmTeam(0, [0, 1, 2]));
        Assert.False(w.ConfigureTera(0, 0, "Rock"));
        w.ConfirmTeam(1, [0, 1, 2]);
        Assert.Null(w.Units[0].Build.TeraType);
        w.Step(Tera);
        Assert.Equal("Fairy", w.Units[0].Build.TeraType);
        var codec = new Showdown(Data);
        Assert.Throws<FormatException>(() => codec.Import(Showdown.Starter.Replace("Absol", "Absol-Mega").Replace("Pressure", "Magic Bounce")));
    }

    [Fact]
    public void AllEighteenTypesReplaceDefenseAndPreserveOffensiveStab()
    {
        var formula = new DamageFormula(Data);
        foreach (string type in Data.TypeChart.Keys)
        {
            var w = new BattleWorld(Data);
            var u = w.Spawn(Build("charizard") with { ChangedType = "Normal", PlannedTera = type });
            w.Step(Tera);
            Assert.Null(u.Build.ChangedType);
            foreach (string attack in Data.TypeChart.Keys)
            {
                Assert.Equal(type == attack, u.Build.HasType(attack));
                Assert.Equal(Data.TypeChart[attack][type], formula.Effectiveness(attack, u.Build, Weather.Clear));
                bool original = attack is "Fire" or "Flying";
                double stab = original && type == attack ? 2 : original || attack == type ? 1.5 : 1;
                Assert.Equal(stab, DamageFormula.Stab(u.Build, attack));
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LostHoverDoesNotGrantExtraGroundImmunityOrCancelJump(bool jump)
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build("charizard") with { PlannedTera = "Electric" });
        w.Spawn(Build(), 4000);
        w.Step(new FrameInput(Jump: jump));
        w.Step([Tera], [new(1, 0, "earthquake", new(100, false))]);
        Assert.Equal(jump, u.IsAirborne);
        Assert.Equal(jump, u.Hp == u.MaxHp);
    }

    [Theory]
    [InlineData("scizor", 0, "Physical")]
    [InlineData("alakazam", 0, "Special")]
    [InlineData("mew", 0, "Special")]
    [InlineData("scizor", 3, "Special")]
    public void TeraBlastResolvesPerHitIncludingStagesAndTie(string species, int boost, string category)
    {
        var blast = Data.Moves["terablast"];
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(species) with { PlannedTera = "Dark", Stages = new(Spa: boost) }, moves: ["terablast"]);
        var target = w.Spawn(Build(), 4500);
        Assert.Same(blast, DamageFormula.ResolveMove(u.Build, blast));
        w.Step([Tera], [new(0, 1, "terablast", new(100, false))]);
        var expected = blast with { Base = blast.Base with { Id = "reference", Type = "Dark", Category = category } };
        var resolved = DamageFormula.ResolveMove(u.Build, blast);
        Assert.Equal(("Dark", category), (resolved.Base.Type, resolved.Base.Category));
        Assert.Equal(new DamageFormula(Data).Calculate(u.Build, target.Build, expected), target.MaxHp - target.Hp);
        Assert.Equal(("Normal", "Special"), (blast.Base.Type, blast.Base.Category));
    }

    [Fact]
    public void TeraBlastUsesNewTypeForAbsorptionAndResistBerries()
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build() with { PlannedTera = "Water" });
        var absorb = w.Spawn(Build() with { Ability = "waterabsorb" });
        var resist = w.Spawn(Build("charizard") with { Item = "passhoberry" });
        var other = w.Spawn(Build("charizard"));
        w.Step([Tera], [new(0, 1, "terablast", new(100, false)), new(0, 2, "terablast", new(100, false)), new(0, 3, "terablast", new(100, false))]);
        Assert.Equal(absorb.MaxHp, absorb.Hp);
        Assert.Empty(resist.Build.Item);
        Assert.InRange(resist.MaxHp - resist.Hp, 1, other.MaxHp - other.Hp - 1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EitherOrderPersistsOnBenchAndFaintEndsBothWithoutRefund(bool megaFirst)
    {
        var w = Start().Begin(Data);
        var u = w.Units[0];
        w.Step(megaFirst ? Mega : Tera);
        w.Step(megaFirst ? Tera : Mega);
        w.Step(new FrameInput(SwitchTo: 1)); w.Run(41);
        Assert.Same(u, w.Teams[0].Members[1]);
        Assert.True(u.IsMega);
        Assert.Equal("Water", u.Build.TeraType);
        Assert.False(w.CanActivate(0, Gimmick.Mega));
        Assert.False(w.CanActivate(0, Gimmick.Terastallize));
        Assert.True(w.CanActivate(1, Gimmick.Mega));
        w.Run(330); w.Step(new FrameInput(SwitchTo: 1)); w.Run(41);
        Assert.Same(u, w.Units[0]);
        Assert.Equal("absolmega", u.Build.Species.Id);
        Assert.Equal("Water", u.Build.TeraType);
        w.Step([], [new(1, 0, "tackle", new(100, false, PowerOverride: 4000))]);
        Assert.Equal(0, u.Hp);
        Assert.Equal("absol", u.Build.Species.Id);
        Assert.Equal("pressure", u.Build.Ability);
        Assert.Null(u.Build.TeraType);
        w.Run(BattleWorld.FaintTicks + BattleWorld.ReadyTicks);
        w.Step(new FrameInput(ItemSlot: 0, ItemTarget: 1)); w.Run(89);
        Assert.Equal(u.MaxHp / 2, u.Hp);
        Assert.Equal(Both, w.Gimmicks.Used(0));
        Assert.False(u.IsMega);
    }

    [Theory]
    [InlineData(1, Both, Gimmick.Mega)]
    [InlineData(2, Gimmick.Terastallize, Gimmick.Terastallize)]
    [InlineData(2, Gimmick.Mega, Gimmick.Mega)]
    [InlineData(2, Gimmick.None, Gimmick.None)]
    public void RoomRulesLimitEachTeamIndependently(int limit, Gimmick allowed, Gimmick expected)
    {
        var w = new BattleWorld(Data, gimmicks: new(limit, allowed));
        w.Spawn(Build("absol") with { Item = "absolite" });
        w.Spawn(Build());
        w.Step([Mega, Tera]); w.Step(Tera);
        Assert.Equal(expected, w.Gimmicks.Used(0));
        Assert.Equal(allowed & Gimmick.Terastallize, w.Gimmicks.Used(1));
        Assert.False(new RoomRules(Gimmicks: new(3)).Valid());
        Assert.False(new RoomRules(Gimmicks: new(1, (Gimmick)16)).Valid());
    }

    [Fact]
    public void BlockedInputsCannotSpendOrQueueATransformation()
    {
        var w = Start().Begin(Data);
        w.Step(Mega with { ItemSlot = 0 });
        w.Step(new FrameInput(Dodge: true));
        w.Step(Tera); w.Run(15);
        w.Step(Mega with { SwitchTo = 1 });
        w.Step(Tera); w.Run(40);
        Assert.Equal(Gimmick.None, w.Gimmicks.Used(0));
        Assert.True(w.CanActivate(0, Gimmick.Mega));
    }

    [Fact]
    public void NetworkPreservesOneShotAcrossBurstsRejectsCombinedFlagsAndConfirmsBothTeams()
    {
        var invalid = BattlePackets.Inputs([new(1, new(GimmickTrigger: Both))]);
        Assert.Throws<InvalidDataException>(() => BattlePackets.ReadInputs(invalid));
        List<Notice> packets = [];
        var match = new Match(Data, Start().Setup, (i, n) => { if (i == 0) packets.Add(n); });
        for (int i = 0; i < 2; i++) match.Receive(i, new("pick", Picks: [0, 1, 2], Confirm: true));
        var burst = BattlePackets.Inputs([new(1, Mega), new(2, new(X: 500))]);
        Assert.Equal(41, burst.Length);
        foreach (var packet in BattlePackets.ReadInputs(burst)) match.Input(0, packet, 60);
        match.Input(1, new(1, Tera), 60);
        match.Step();
        match.Input(0, new(1, Mega), 60);
        match.Step();
        var notice = BattlePackets.ReadSnapshot(BattlePackets.Snapshot(packets.Last()));
        Assert.Equal(Mega with { X = 500 }, notice.Frames![0][0]);
        Assert.Equal(Tera, notice.Frames[0][1]);
        Assert.All(notice.Frames[1], f => Assert.Equal(Gimmick.None, f.GimmickTrigger));
        Assert.Equal("absolmega", notice.State!.Left.Species);
        Assert.Equal(Gimmick.Mega, notice.State.Left.Used);
        Assert.Equal(Gimmick.Terastallize, notice.State.Right.Used);
        Assert.Equal("Water", notice.State.Right.Tera);
    }

    [Fact]
    public void ReplayVerifiesTransformedReserveAndFaintThroughFinalFrame()
    {
        var start = Start();
        var fragile = new Showdown(Data).Import(string.Join("\n\n", Enumerable.Repeat("Shedinja\nAbility: Wonder Guard\n- Shadow Ball", 6)));
        start = start with { Setup = start.Setup with { Rules = new(Weather: Weather.Sandstorm), Teams = [start.Setup.Teams[0], fragile] } };
        var world = start.Begin(Data);
        var recorder = new ReplayRecorder(start, 0);
        for (int i = 0; i < 1200 && world.Phase != BattlePhase.Finished; i++)
        {
            FrameInput[] pair = i switch { 0 => [Mega, Tera], 1 => [new(SwitchTo: 1), default], _ => [default, default] };
            world.Step(pair);
            recorder.Append(world, pair, default);
        }
        using var bytes = new MemoryStream();
        recorder.Save(bytes); bytes.Position = 0;
        using var player = new ReplayPlayer(bytes, Data);
        Assert.True(player.Step());
        Assert.True(player.World.Units[0].IsMega);
        Assert.Equal("Bug", player.World.Units[1].Build.TeraType);
        while (player.Step()) { }
        Assert.True(player.World.Teams[0].Members[1].IsMega);
        Assert.Equal(MatchState.Read(world), MatchState.Read(player.World));
    }
}
