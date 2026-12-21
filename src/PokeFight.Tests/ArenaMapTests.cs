using System.Text.Json;
using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Net;
using PokeFight.Core.Teams;
using Xunit;
using static PokeFight.Tests.SkillFixture;

namespace PokeFight.Tests;

public class ArenaMapTests
{
    [Fact]
    public void LegacyRoomsUseOpenFloorAndKeepNight()
    {
        var old = JsonSerializer.Deserialize<RoomRules>("""{"night":true}""", MatchProtocol.Json)!;
        Assert.True(old.Valid());
        Assert.Equal(DayPhase.Night, old.Lighting);
        Assert.Equal(ArenaId.League, old.Map);
        Assert.Empty(ArenaMaps.Get(old.Map).Obstacles);
        Assert.False((old with { Time = DayPhase.Cycle }).Valid());
    }

    [Fact]
    public void AllStartingPositionsAreClearAndCoverIsSymmetric()
    {
        foreach (var id in Enum.GetValues<ArenaId>())
        {
            var map = ArenaMaps.Get(id);
            var world = new BattleWorld(Data, map);
            foreach (var (x, z) in new[] { (-3600, 1250), (3600, -550), (-3400, 2050), (3400, 2050), (-3400, -2050), (3400, -2050) })
                Assert.Equal(0, world.Spawn(Build(), x, z).Position.Y);
            Assert.Equal(id is ArenaId.Creek or ArenaId.Caldera or ArenaId.Ruins, map.Obstacles.Count > 0);
            foreach (var b in map.Obstacles) Assert.Contains(new Obstacle(-b.MaxX, -b.MinX, -b.MaxZ, -b.MinZ, b.Height), map.Obstacles);
        }
    }

    [Fact]
    public void StumpStopsRunningAndCanBeMountedByJumping()
    {
        var world = new BattleWorld(Data, ArenaMaps.Get(ArenaId.Creek));
        var unit = world.Spawn(Build("absol"), -4200, 2600);
        for (int i = 0; i < 40; i++) world.Step(new FrameInput(X: 1000, Sprint: true));
        Assert.Equal(-3150, unit.Position.X);
        for (int i = 0; i < 45; i++) world.Step(new FrameInput(X: i < 17 ? 1000 : 0, Jump: i == 0));
        Assert.True(unit.Position.X > -3150);
        Assert.Equal(920, unit.Position.Y);
    }

    [Theory]
    [InlineData(ArenaId.Creek, "thunderbolt", false)]
    [InlineData(ArenaId.Creek, "aurasphere", true)]
    [InlineData(ArenaId.League, "thunderbolt", true)]
    public void CoverClipsStraightBeamsButNotHoming(ArenaId id, string move, bool damage)
    {
        var world = new BattleWorld(Data, ArenaMaps.Get(id));
        world.Spawn(Build(), -4500, 2600, moves: [move]);
        var target = world.Spawn(Build(), 1000, 2600);
        world.Step(new FrameInput(Skill: 0, Aim: new(1000, 2600)));
        world.Run(70);
        Assert.Equal(damage, target.Hp < target.MaxHp);
    }

    [Theory]
    [InlineData(ArenaId.Creek, -3150)]
    [InlineData(ArenaId.League, 9650)]
    public void PredictionAndAuthorityUseTheSameRoomLayout(ArenaId map, int expectedX)
    {
        var team = new Showdown(Data).Import(Showdown.Starter);
        var setup = new MatchSetup(new(4, Map: map), 42, [team, team], [[], []]);
        var world = new MatchStart(setup, [[0, 1, 2, 3], [0, 1, 2, 3]], 0).Begin(Data);
        var prediction = new Prediction(world, 0);
        var input = new FrameInput(X: 1000, Sprint: true);
        for (int i = 1; i <= 180; i++)
        {
            prediction.Predict(input);
            world.Step([input, default]);
            Assert.Equal(prediction.Motion.Position, world.Units[0].Position);
            prediction.Confirm(i);
        }
        Assert.Equal(expectedX, world.Units[0].Position.X);
        Assert.Equal(0, prediction.Corrections);
    }

    [Fact]
    public void DiagonalDashDoesNotTunnelThroughTreeStumpOrTriggerPivot()
    {
        var world = new BattleWorld(Data, ArenaMaps.Get(ArenaId.Creek));
        var user = world.Spawn(Build(), -4500, 300, moves: ["uturn"]);
        var target = world.Spawn(Build(), 0, 4800);
        world.Step(new FrameInput(Skill: 0, Aim: new(0, 4800)));
        world.Run(23);
        Assert.Equal(new Position(-3100, 0, 1700), user.Position);
        Assert.Equal(target.MaxHp, target.Hp);
        Assert.Equal(0, user.Skills.PivotTicks);
    }

    [Fact]
    public void RayUsesClosestBoxInEitherDirectionAndRespectsHeight()
    {
        var a = new Arena(7000, new Obstacle(2000, 2300, -1000, 1000, 900), new Obstacle(-500, 500, -950, 950, 920));
        Assert.Equal(3500, a.ClearRange(new(-4000, 0, 0), 1, 0, 8000));
        Assert.Equal(1700, a.ClearRange(new(4000, 0, 0), -1, 0, 8000));
        Assert.Equal(8000, a.ClearRange(new(-4000, 920, 0), 1, 0, 8000));
        Assert.Equal(8000, a.ClearRange(new(-4000, 0, 1001), 1, 0, 8000));
        Assert.Equal(3050, a.ClearRange(new(0, 0, -4000), 0, 1, 8000));
    }
}
