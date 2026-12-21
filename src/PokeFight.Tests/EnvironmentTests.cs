using PokeFight.Core.Combat;
using PokeFight.Core.Formulas;
using Xunit;
using static PokeFight.Tests.SkillFixture;

namespace PokeFight.Tests;

public class EnvironmentTests
{
    private static BattleWorld Field(string move, string second = "tackle")
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build(), moves: [move, second]); w.Spawn(Build(), 1500);
        w.Step(new FrameInput(Skill: 0)); w.Run(26);
        return w;
    }
    [Theory]
    [InlineData("raindance", Weather.Rain)]
    [InlineData("sunnyday", Weather.Sun)]
    [InlineData("sandstorm", Weather.Sandstorm)]
    [InlineData("snowscape", Weather.Snow)]
    public void WeatherActionsExpireWithoutAdvancingDuringPause(string move, Weather weather)
    {
        var w = Field(move); Assert.Equal(weather, w.Weather);
        w.Pause(BattlePhase.TeamPreview, 30); w.Run(30);
        Assert.Equal(1800, w.WeatherTicks);
        var events = new List<Weather>(); w.OnWeatherChanged += events.Add;
        w.Run(1799); Assert.Equal(weather, w.Weather);
        w.Step(); Assert.Equal(Weather.Clear, w.Weather); Assert.Equal([Weather.Clear], events);
    }
    [Theory]
    [InlineData("electricterrain", Terrain.Electric)]
    [InlineData("mistyterrain", Terrain.Misty)]
    [InlineData("grassyterrain", Terrain.Grassy)]
    [InlineData("psychicterrain", Terrain.Psychic)]
    public void TerrainActionsRefreshAndExpire(string move, Terrain terrain)
    {
        var w = Field(move); Assert.Equal(terrain, w.Terrain);
        w.Run(50); w.Terrain = terrain; Assert.Equal(1800, w.TerrainTicks);
        w.Run(1800); Assert.Equal(Terrain.None, w.Terrain);
    }
    [Fact]
    public void RainLocksThunderAfterWeatherCastEvenWithBackwardsAim()
    {
        var w = Field("raindance", "thunder"); w.Run(20);
        w.Step(new FrameInput(Skill: 1, Aim: new(-8000, 0)));
        Assert.True(w.Units[0].Skills.Cast!.Wheel.Shape.AutoLock);
        w.Run(39);
        for (int i = 0; i < 36; i++) w.Step([default, new(Z: 1000)]);
        Assert.True(w.Units[1].Hp < w.Units[1].MaxHp);
    }
    [Fact]
    public void PsychicTerrainStopsPriorityAndSecondaryBeforeDefenseButNotAirborne()
    {
        var w = Field("psychicterrain"); var u = w.Units[1];
        w.Step([], [new(0, 1, "fakeout")]); Assert.Equal(u.MaxHp, u.Hp); Assert.Equal(0, u.Skills.StunTicks);
        w.Step([default, new(Jump: true)], [new(0, 1, "fakeout")]); Assert.True(u.Hp < u.MaxHp); Assert.Equal(48, u.Skills.StunTicks);
    }
    [Fact]
    public void TrickRoomInvertsMovementAndChargeWithoutChangingPriorityTimings()
    {
        var w = new BattleWorld(Data);
        var slow = w.Spawn(Build(), moves: ["trickroom", "solarbeam", "quickattack"]);
        var fast = w.Spawn(Build("jolteon"), 3000, moves: ["solarbeam", "quickattack"]);
        w.Step([new(X: 1000, Skill: 1), new(X: 1000, Skill: 0)]);
        Assert.True(slow.Position.X < fast.Position.X - 3000);
        Assert.True(slow.Skills.Cast!.ChargeTicks > fast.Skills.Cast!.ChargeTicks);
        w.Run(180); w.Step(new FrameInput(Skill: 0)); w.Run(119);
        Assert.Equal(1200, w.TrickRoomTicks);
        w.Run(120);
        var x = slow.Position.X; var y = fast.Position.X;
        w.Step([new(X: 1000, Skill: 1), new(X: 1000, Skill: 0)]);
        Assert.True(slow.Position.X - x > fast.Position.X - y);
        Assert.True(slow.Skills.Cast!.ChargeTicks < fast.Skills.Cast!.ChargeTicks);
        w.Run(90); w.Step([new(Skill: 2), new(Skill: 1)]);
        Assert.Equal(slow.Skills.Cast!.ChargeTicks, fast.Skills.Cast!.ChargeTicks);
        w.Run(w.TrickRoomTicks); Assert.Equal(0, w.TrickRoomTicks);
    }
    [Theory]
    [InlineData("reflect", "tackle", true)]
    [InlineData("lightscreen", "watergun", true)]
    [InlineData("reflect", "watergun", false)]
    [InlineData("auroraveil", "watergun", false)]
    public void ScreensOnlyHalveMatchingDamageAndDefogClears(string field, string move, bool reduced)
    {
        var w = Field(field); var u = w.Units[0];
        HitRequest hit = new(1, 0, move, new(100, false));
        w.Step([], [hit]); int taken = u.MaxHp - u.Hp;
        w.Step([], [new(1, 0, "defog"), hit]); int full = u.MaxHp - u.Hp - taken;
        Assert.Equal(reduced ? full / 2 : full, taken);
    }
    [Fact]
    public void EntryAbilitiesAndWeatherSpeedInteractWithSideTimers()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build() with { Ability = "swiftswim" }, moves: ["tailwind"]);
        w.Spawn(Build() with { Ability = "drizzle", Item = "damprock" });
        Assert.Equal(2700, w.WeatherTicks);
        w.Spawn(Build() with { Ability = "intimidate" }); Assert.Equal(-1, u.Build.Stages.Atk);
        w.Spawn(Build() with { Ability = "psychicsurge" }); Assert.Equal(Terrain.Psychic, w.Terrain);
        w.Step(new FrameInput(Skill: 0)); w.Run(27);
        Assert.Equal(u.Build.Stats.Spe * 4, u.EffectiveSpeed);
        w.Run(w.Side(0).Tailwind); Assert.Equal(0, w.Side(0).Tailwind);
        w.Step(); Assert.Equal(u.Build.Stats.Spe * 2, u.EffectiveSpeed);
        w.Spawn(Build() with { Ability = "deltastream" }); Assert.Equal(Weather.StrongWinds, w.Weather);
        var f = new DamageFormula(Data); var bird = Build("charizard");
        int normal = f.Calculate(Build(), bird, Data.Moves["thunderbolt"]);
        Assert.Equal(normal / 2, f.Calculate(Build(), bird, Data.Moves["thunderbolt"], new(Weather: w.Weather)));
    }
    [Fact]
    public void SandAndGrassyTerrainRespectImmunitiesAndJumping()
    {
        var w = new BattleWorld(Data) { Weather = Weather.Sandstorm };
        var a = w.Spawn(Build()); var b = w.Spawn(Build("garchomp"));
        w.Run(120); Assert.Equal(b.MaxHp, b.Hp); Assert.Equal(a.MaxHp - a.MaxHp / 16, a.Hp);
        w.Terrain = Terrain.Grassy; w.Weather = Weather.Clear;
        w.Run(119); w.Step(new FrameInput(Jump: true));
        Assert.True(a.Hp < a.MaxHp);
        w.Run(120); Assert.Equal(a.MaxHp, a.Hp);
    }
    [Fact]
    public void SunChargesSolarBeamImmediatelyAndSnowEnablesVeil()
    {
        var w = Field("sunnyday", "solarbeam"); w.Run(20); w.Step(new FrameInput(Skill: 1));
        Assert.True(w.Units[1].Hp < w.Units[1].MaxHp);
        w = Field("snowscape", "auroraveil"); w.Run(20); w.Step(new FrameInput(Skill: 1)); w.Run(26);
        Assert.Equal(1800, w.Side(0).AuroraVeil);
    }

    [Fact]
    public void ExtendedSandUsesElapsedTimeNotRemainingTimeAndTerrainSurvivesOtherEntries()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build() with { Ability = "sandstream", Item = "smoothrock" });
        w.Run(119); Assert.Equal(u.MaxHp, u.Hp);
        w.Step(); Assert.Equal(u.MaxHp - u.MaxHp / 16, u.Hp);
        w.Spawn(Build() with { Ability = "grassysurge" }); w.Run(10);
        w.Spawn(Build()); Assert.Equal(1790, w.TerrainTicks); Assert.Equal(2570, w.WeatherTicks);
    }
    [Fact]
    public void TailwindReducesOrdinaryCooldownAndProtectsPriorityTiming()
    {
        var w = Field("tailwind", "thunderbolt"); w.Run(30);
        w.Step(new FrameInput(Skill: 1)); w.Run(28);
        Assert.Equal(135, w.Units[0].Skills.Cooldown(1));
    }
    [Theory]
    [InlineData("hurricane", Weather.HeavyRain)]
    [InlineData("blizzard", Weather.Snow)]
    public void WeatherAssistedAttacksAcquireTargetsRegardlessOfAim(string move, Weather weather)
    {
        var w = new BattleWorld(Data) { Weather = weather };
        var u = w.Spawn(Build(), moves: [move]); var t = w.Spawn(Build(), 5000);
        w.Step(new FrameInput(Skill: 0, Aim: new(-5000, 0)));
        Assert.True(u.Skills.Cast!.Wheel.Shape.AutoLock); w.Run(35); Assert.True(t.Hp < t.MaxHp);
    }
    [Fact]
    public void LastTerrainTickStillBlocksOpposingPriorityButExpiresAfterImpact()
    {
        var w = new BattleWorld(Data); w.SetTerrain(Terrain.Psychic, 1);
        w.Spawn(Build()); var target = w.Spawn(Build());
        HitRequest hit = new(0, 1, "quickattack", new(100, false));
        w.Step([], [hit]); Assert.Equal(target.MaxHp, target.Hp); Assert.Equal(Terrain.None, w.Terrain);
        w.Step([], [hit]); Assert.True(target.Hp < target.MaxHp);
    }
}
