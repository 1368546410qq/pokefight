using Microsoft.Extensions.Logging.Abstractions;
using PokeFight.Core.Combat;
using PokeFight.Core.Formulas;
using PokeFight.Core.Net;
using PokeFight.Core.Profiles;
using PokeFight.Core.Teams;
using PokeFight.Server.Accounts;
using PokeFight.Server.Lobby;
using Xunit;
using static PokeFight.Tests.SkillFixture;

namespace PokeFight.Tests;

public class RankedAndProfileTests
{
    [Fact]
    public void TierPointsMapCorrectlyAndMegaAdjustsUpward()
    {
        Assert.Equal(7, TierPoints.CostForTier("AG"));
        Assert.Equal(6, TierPoints.CostForTier("Uber"));
        Assert.Equal(5, TierPoints.CostForTier("OU"));
        Assert.Equal(4, TierPoints.CostForTier("UUBL"));
        Assert.Equal(3, TierPoints.CostForTier("UU"));
        Assert.Equal(2, TierPoints.CostForTier("RU"));
        Assert.Equal(1, TierPoints.CostForTier("PU"));
        Assert.Equal(1, TierPoints.CostForTier("LC"));

        var baseSet = new TeamSet("charizard", "blaze", "", "modest", "Fire",
            new(31, 31, 31, 31, 31, 31), new(0, 0, 0, 252, 4, 252), ["flamethrower"], 50, "", "", false);
        var megaSet = baseSet with { Item = "charizarditex" };
        var plainInfo = TierPoints.EvaluateMember(Data, baseSet);
        var megaInfo = TierPoints.EvaluateMember(Data, megaSet);
        Assert.True(megaInfo.Points >= plainInfo.Points);
    }

    [Fact]
    public void RankedQueueRejectsOverBudgetTeamAndAcceptsBudgetTeam()
    {
        var lobby = new MatchLobby(Data, NullLogger<MatchLobby>.Instance);
        var notices = new List<Notice>();
        var p = new Player(n => notices.Add(n));
        var codec = new Showdown(Data);

        var expensive = codec.Import("""
            Arceus
            Ability: Multitype
            - Judgment

            Koraidon
            Ability: Orichalcum Pulse
            - Collision Course

            Miraidon
            Ability: Hadron Engine
            - Electro Drift

            Calyrex-Shadow
            Ability: As One (Spectrier)
            - Astral Barrage

            Zacian-Crowned
            Ability: Intrepid Sword
            - Iron Head

            Kyogre
            Ability: Drizzle
            - Water Spout
            """);
        var evalExp = TierPoints.EvaluateTeam(Data, expensive);
        Assert.False(evalExp.IsLegal);
        lobby.Receive(p, new("ranked", Team: codec.Export(expensive), Bag: [], Rules: new(Count: 3, Ranked: true)));
        Assert.Contains(notices, n => n.Kind == "error" && n.Message != null && n.Message.Contains("超出上限"));

        notices.Clear();
        var starter = codec.Import(Showdown.Starter);
        var evalStarter = TierPoints.EvaluateTeam(Data, starter);
        // Ensure a guaranteed <=20 budget team using low-tier Pokémon
        var budget = codec.Import("""
            Pikachu
            Ability: Static
            - Thunderbolt

            Bulbasaur
            Ability: Overgrow
            - Giga Drain

            Charmander
            Ability: Blaze
            - Flamethrower

            Squirtle
            Ability: Torrent
            - Water Gun

            Eevee
            Ability: Adaptability
            - Tackle

            Meowth
            Ability: Pickup
            - Bite
            """);
        Assert.True(TierPoints.EvaluateTeam(Data, budget).IsLegal);
        lobby.Receive(p, new("ranked", Team: codec.Export(budget), Bag: [], Rules: new(Count: 3, Ranked: true)));
        Assert.Contains(notices, n => n.Kind == "waiting" && n.Rules!.Ranked);
    }

    [Fact]
    public void AccountRegisterLoginUpdateAndMatchProgressionWork()
    {
        string temp = Path.Combine(Path.GetTempPath(), $"pokefight-acc-{Guid.NewGuid():N}.json");
        try
        {
            var store = new AccountStore(temp);
            var reg = store.Register("ash01", "pikachu123", "小智", "red");
            Assert.True(reg.Ok);
            Assert.NotNull(reg.Token);
            Assert.Equal("小智", reg.Profile!.DisplayName);
            Assert.Equal("新手球", reg.Profile.RankTier);

            var dup = store.Register("ash01", "other123", "重复", "blue");
            Assert.False(dup.Ok);

            var badPwd = store.Login("ash01", "wrong");
            Assert.False(badPwd.Ok);

            var login = store.Login("ash01", "pikachu123");
            Assert.True(login.Ok);

            var upd = store.UpdateTrainer(login.Token, "冠军小智", "cynthia");
            Assert.True(upd.Ok);
            Assert.Equal("cynthia", upd.Profile!.TrainerSprite);
            Assert.Equal("冠军小智", upd.Profile.DisplayName);

            var match = store.RecordMatch("ash01", won: true, draw: false, ranked: true, opponentRating: 1000, ["pikachu", "charizard"]);
            Assert.NotNull(match);
            Assert.True(match!.RatingDelta > 0);
            Assert.Equal(1000 + match.RatingDelta, match.NewRating);
            Assert.Equal(2, match.FriendshipGains.Length);
            Assert.Equal(FriendshipRules.Initial + FriendshipRules.WinGain, match.FriendshipGains[0].After);

            // Reload from disk verifies atomic persistence
            var reloaded = new AccountStore(temp);
            Assert.Equal(FriendshipRules.Initial + FriendshipRules.WinGain, reloaded.GetFriendship("ash01", "pikachu"));
            Assert.Single(reloaded.Leaderboard());
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    [Fact]
    public void ReturnAndFrustrationScaleWithFriendship()
    {
        var wLow = new BattleWorld(Data);
        wLow.Spawn(Build("eevee") with { Friendship = 50 }, moves: ["return", "frustration"]);
        var fLow = wLow.Spawn(Build("snorlax"), 1400);
        wLow.Step(hits: [new(0, 1, "return", new(Roll: 100, Critical: false))]);
        int lowReturnDmg = fLow.MaxHp - fLow.Hp;

        var wHigh = new BattleWorld(Data);
        wHigh.Spawn(Build("eevee") with { Friendship = 255 }, moves: ["return", "frustration"]);
        var fHigh = wHigh.Spawn(Build("snorlax"), 1400);
        wHigh.Step(hits: [new(0, 1, "return", new(Roll: 100, Critical: false))]);
        int highReturnDmg = fHigh.MaxHp - fHigh.Hp;

        Assert.True(highReturnDmg > lowReturnDmg * 3);

        var wFrust = new BattleWorld(Data);
        wFrust.Spawn(Build("eevee") with { Friendship = 0 }, moves: ["frustration"]);
        var fFrust = wFrust.Spawn(Build("snorlax"), 1400);
        wFrust.Step(hits: [new(0, 1, "frustration", new(Roll: 100, Critical: false))]);
        Assert.Equal(highReturnDmg, fFrust.MaxHp - fFrust.Hp);
    }

    [Fact]
    public void FriendshipLevelsAndRankTiersAreConsistent()
    {
        Assert.Equal(1, FriendshipRules.LevelOf(70));
        Assert.Equal(2, FriendshipRules.LevelOf(110));
        Assert.Equal(3, FriendshipRules.LevelOf(160));
        Assert.Equal(4, FriendshipRules.LevelOf(220));
        Assert.Equal(5, FriendshipRules.LevelOf(255));
        Assert.Equal("灵魂搭档", FriendshipRules.TitleOf(255));

        Assert.Equal("新手球", RankSystem.GetRankTier(1000));
        Assert.Equal("超级球", RankSystem.GetRankTier(1150));
        Assert.Equal("高级球", RankSystem.GetRankTier(1350));
        Assert.Equal("大师球", RankSystem.GetRankTier(1550));
        Assert.Equal("冠军球", RankSystem.GetRankTier(1750));
    }
}
