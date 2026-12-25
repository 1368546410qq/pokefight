using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PokeFight.Core.Combat;
using PokeFight.Core.Formulas;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Net;
using PokeFight.Core.Teams;
using PokeFight.Server.Lobby;
using PokeFight.Server.Simulation;
using Xunit;
using static PokeFight.Tests.SkillFixture;

namespace PokeFight.Tests;

public class OnlineTests
{
    private readonly Showdown _codec = new(Data);
    private readonly MatchLobby _lobby = new(Data, NullLogger<MatchLobby>.Instance);
    private readonly List<Notice> _a = [], _b = [];
    private static Command Create => new("create", Showdown.Starter, [TrainerItem.FullHeal], new(3, false, true, Weather.Rain, Terrain.Grassy, 200));
    private static T Wire<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, MatchProtocol.Json), MatchProtocol.Json)!;

    [Fact]
    public void ShowdownRoundTripAndBattleLevel()
    {
        var text = Showdown.Starter.Replace("Absol", "Ace (Absol) (M)").Replace("Ability: Pressure",
            "Ability: Pressure\nLevel: 100\nTimid Nature\nShiny: Yes\nTera Type: Water\nEVs: 252 SpA / 4 SpD / 252 Spe\nIVs: 0 Atk");
        var team = _codec.Import(text.ReplaceLineEndings("\r\n"));
        var normalized = _codec.Export(team);
        Assert.Equal(normalized, _codec.Export(_codec.Import(normalized)));
        Assert.Contains("Ace (Absol) (M) @ Life Orb", normalized);
        Assert.Equal(0, team[0].Ivs.Atk);
        Assert.Equal(31, team[0].Ivs.Hp);
        Assert.Equal(252, team[0].Evs.Spa);
        Assert.Equal("Water", team[0].Tera);
        Assert.Null(team[0].ToMember(Data).Build.TeraType);
        Assert.Equal(50, team[0].ToMember(Data).Build.Level);
    }

    [Theory]
    [InlineData("Pressure", "Blaze")]
    [InlineData("Pressure", "Pressure\nIVs: 32 Atk")]
    [InlineData("Pressure", "Pressure\nEVs: 253 SpA")]
    [InlineData("Pressure", "Pressure\nEVs: 252 Atk / 252 Spe / 8 HP")]
    [InlineData("Pressure", "Pressure\nEVs: 4 Atk / 8 Atk")]
    [InlineData("Pressure", "Pressure\nTera Type: Unknown")]
    [InlineData("Pressure", "Pressure\nUnknown Nature")]
    [InlineData("Life Orb", "Missing Item")]
    [InlineData("Sucker Punch", "Thunderbolt")]
    [InlineData("Ice Beam", "Spore")]
    [InlineData("Ice Beam", "Ice Beam\n- Slash")]
    [InlineData("Absol", "MissingNo")]
    public void InvalidSetsAreRejected(string value, string replacement) =>
        Assert.Throws<FormatException>(() => _codec.Import(Showdown.Starter.Replace(value, replacement)));

    [Fact]
    public void ServerRejectsInvalidRequestsBeforeCreatingRoom()
    {
        var a = new Player(_a.Add);
        foreach (var cmd in new[] { Create with { Team = "Absol\n- Protect" }, Create with { Bag = [0,0,0,0] },
            Create with { Bag = [(TrainerItem)999] }, Create with { Rules = new(5) }, Create with { Rules = new(3, FourPlayers:true) }, Create with { Rules = new(Durability: -1) },
            Create with { Rules = new(Map: (ArenaId)99) }, Create with { Rules = new(Time: (DayPhase)42) },
            Create with { Rules = new(Terrain: (Terrain)42) } }) _lobby.Receive(a, cmd);
        Assert.All(_a, n => Assert.Equal("error", n.Kind));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Command>("""{"kind":"input","hp":999,"side":1}""", MatchProtocol.Json));
    }

    [Theory]
    [InlineData(ArenaId.League, DayPhase.Noon)]
    [InlineData(ArenaId.Creek, DayPhase.Cycle)]
    [InlineData(ArenaId.Caldera, DayPhase.Night)]
    [InlineData(ArenaId.Glacier, DayPhase.Dawn)]
    [InlineData(ArenaId.Ruins, DayPhase.Dusk)]
    [InlineData(ArenaId.Harbor, DayPhase.Cycle)]
    public void RoomRulesAndPrivateSelectionAreEnforced(ArenaId map, DayPhase time)
    {
        var a = new Player(_a.Add); var b = new Player(_b.Add);
        var request = Create with { Rules = Create.Rules! with { Night = false, Map = map, Time = time } };
        _lobby.Receive(a, Wire(request));
        var join = Create with { Kind = "join", Code = _a.Single().Code, Rules = new(6) };
        _lobby.Receive(a, join);
        Assert.Equal("error", _a.Last().Kind);
        _lobby.Receive(b, join);
        Assert.Equal(1, _b.Single().Side);
        Assert.Equal(request.Rules, _b.Single().Rules);
        _lobby.Receive(a, new("pick", Picks: [1, 1, 2], Confirm: true));
        Assert.Equal("error", _a.Last().Kind);
        _lobby.Receive(a, new("pick", Picks: [2, 0, 1], Confirm: true));
        Assert.True(_b.Last().Ready);
        Assert.All(_b, n => Assert.Null(n.Start));
        _lobby.Receive(a, new("pick", Picks: [0, 1, 2], Confirm: true));
        Assert.Equal("error", _a.Last().Kind);
        _lobby.Receive(b, new("pick", Picks: [0, 1, 2], Confirm: true));
        var start = Wire(_b.Last());
        Assert.Equal(request.Rules, start.Start!.Setup.Rules);
        var world = start.Start.Begin(Data);
        Assert.Equal("greninja", world.Units[0].Build.Species.Id);
        Assert.False(world.TrainerItemsEnabled);
        Assert.Equal(start.State, MatchState.Read(world));
        _lobby.Leave(a);
        Assert.Equal("left", _b.Last().Kind);
        _lobby.Receive(b, join);
        Assert.Equal("error", _b.Last().Kind);
    }

    [Fact]
    public void QuickMatchesOnlyEqualSizesAndCleansQueue()
    {
        var quick = Create with { Kind = "quick" };
        var a = new Player(_a.Add); var b = new Player(_b.Add);
        _lobby.Receive(a, quick);
        _lobby.Receive(b, quick with { Rules = new(6) });
        Assert.Equal("waiting", _a.Single().Kind);
        Assert.Equal("waiting", _b.Single().Kind);
        _lobby.Leave(a);
        _lobby.Receive(a, quick with { Rules = new(6) });
        Assert.Equal("preview", _a.Last().Kind);
        Assert.Equal(new RoomRules(6), _b.Last().Rules);
    }

    [Fact]
    public void AuthoritativeSettlementSurvivesForcedSwitches()
    {
        var team = _codec.Import(Showdown.Starter);
        var fragile = _codec.Import(string.Join("\n\n", Enumerable.Repeat("Shedinja\nAbility: Wonder Guard\n- Protect", 6)));
        var game = new Match(Data, new(new(Weather: Weather.Sandstorm), 7, [team, fragile], [[], []]),
            (side, n) => (side == 0 ? _a : _b).Add(n));
        game.Receive(0, new("pick", Picks: [1, 0, 2], Confirm: true));
        game.Receive(1, new("pick", Picks: [0, 1, 2], Confirm: true));
        var client = Wire(_a.Last()).Start!.Begin(Data);
        for (int i = 0; i < 1000 && !game.Finished; i++) game.Step();
        Assert.True(game.Finished);
        foreach (var msg in _a.Where(n => n.Kind == "frames").Select(Wire))
        {
            for (int i = 0; i < msg.Frames!.Length; i++)
            {
                client.Step(msg.Frames[i]);
                Assert.Equal(msg.Events![i], client.Events.ToArray());
            }
            Assert.Equal(msg.State, MatchState.Read(client));
        }
        Assert.Equal(0, _b.Last().State!.Winner);
        Assert.Equal(BattlePhase.Finished, client.Phase);
        Assert.Equal(0, client.Teams[1].Alive);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    public void TimeoutInputAndAuthoritativeFrames(int count)
    {
        var team = _codec.Import(Showdown.Starter);
        var game = new Match(Data, new(new(count), 123, [team, team], [[], []]), (i, n) => (i == 0 ? _a : _b).Add(n));
        game.Receive(1, new("pick", Picks: [2]));
        for (int i = 0; i < BattleWorld.PreviewTicks; i++) game.Step();
        var world = Wire(_a.Last()).Start!.Begin(Data);
        Assert.Equal("greninja", world.Units[1].Build.Species.Id);
        Assert.Equal(count, world.Teams[1].Alive);
        game.Receive(0, new("input", Input: new(X: int.MaxValue)));
        game.Receive(1, new("input", Input: new(X: -800, Skill: 0)));
        game.Receive(1, new("input", Input: new(X: -500)));
        _a.Clear();
        for (int i = 0; i < 60; i++) game.Step();
        Assert.Equal(30, _a.Count);
        Assert.Equal(0, _a[0].Frames![0][0].X);
        Assert.Equal(0, _a[0].Frames![0][1].Skill);
        Assert.Null(_a[0].Frames![1][1].Skill);
        Assert.Equal(0, _a.Last().Frames![0][1].X);
        foreach (var msg in _a.Select(Wire))
        {
            foreach (var frame in msg.Frames!) world.Step(frame);
            Assert.Equal(msg.State, MatchState.Read(world));
        }
    }

    [Fact]
    public void WebSocketFallbackInputCommandRoundTripsWithTick()
    {
        var cmd = new Command("input", Input: new FrameInput(X: 500, Z: -250, Skill: 1), InputTick: 42);
        var wire = Wire(cmd);
        Assert.Equal("input", wire.Kind);
        Assert.Equal(42, wire.InputTick);
        Assert.Equal(500, wire.Input!.Value.X);
        Assert.Equal(1, wire.Input!.Value.Skill);
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("localhost", true)]
    [InlineData("::1", true)]
    [InlineData("frp-example.sakura.cn", false)]
    [InlineData("114.51.4.1", false)]
    public void BattleTransportClassifiesLocalVsRemoteHosts(string host, bool expectedLocal) =>
        Assert.Equal(expectedLocal, PokeFight.Server.Transport.BattleTransport.IsLocalHost(host));
}
