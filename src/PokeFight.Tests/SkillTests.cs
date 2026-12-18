using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Formulas;
using Xunit;
using static PokeFight.Tests.SkillFixture;

namespace PokeFight.Tests;

public class SkillTests
{
    [Theory]
    [InlineData("suckerpunch", 0, 0, 1, 0)]
    [InlineData("aurasphere", -12000, 0, -12001, 0)]
    [InlineData("tackle", 1000, 100, -50, 0)]
    [InlineData("thunderbolt", 13000, 700, 9000, 701)]
    [InlineData("thunder", 5000, 0, 1000, 0)]
    [InlineData("earthquake", 0, -9000, 0, 9001)]
    public void WheelIncludesBoundaryAndRejectsOutside(string id, int x, int z, int missX, int missZ)
    {
        var wheel = new CastWheel(Data.Moves[id].Targeting, default, new(5000, 0));
        Assert.True(wheel.Contains(new(x, 0, z)));
        Assert.False(wheel.Contains(new(missX, 0, missZ)));
    }

    [Fact]
    public void HoldWaitsForReleaseAndAimUpdatesBeforeFiringAtSingleEnemy()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(), moves: ["thunderbolt"]);
        var a = w.Spawn(Build(), 4000);
        var b = w.Spawn(Build(), 0, 13000);
        for (int i = 0; i < 50; i++) w.Step(new FrameInput(Skill: 0, Hold: true));
        Assert.Equal(0, u.Skills.Cooldown(0));
        w.Step(new FrameInput(Aim: new(0, 5000)));
        Assert.Equal(150, u.Skills.Cooldown(0));
        Assert.Equal(a.MaxHp, a.Hp);
        Assert.True(b.Hp < b.MaxHp);
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(19, false)]
    public void OnlyEarlyDodgeCancelsCharge(int elapsed, bool cancelled)
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(), moves: ["earthquake"]);
        w.Step(new FrameInput(X: 1000, Skill: 0));
        Assert.Equal(0, u.Position.X);
        w.Run(elapsed - 1);
        w.Step(new FrameInput(Dodge: true));
        Assert.Equal(cancelled, u.IsDodging);
        w.Run(36);
        Assert.Equal(cancelled, u.Skills.Cooldown(0) == 0);
    }

    [Fact]
    public void AuraSphereTracksBeyondRangeAfterLockAndCanBeRedirected()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(), moves: ["aurasphere"]);
        var a = w.Spawn(Build(), 2000);
        var b = w.Spawn(Build(), -12000);
        b.Skills.FollowMeTicks = 40;
        w.Step(new FrameInput(Skill: 0));
        w.Run(26);
        Assert.Equal(113, u.Skills.Cooldown(0));
        Assert.Equal(b.MaxHp, b.Hp);
        for (int i = 0; i < 60; i++) w.Step([default, default, new(X: -1000)]);
        Assert.True(b.Hp < b.MaxHp);
        Assert.Equal(a.MaxHp, a.Hp);
    }

    [Theory]
    [InlineData("thunderbolt", 29)]
    [InlineData("thunder", 75)]
    public void LightningRodDivertsAndAbsorbsElectricity(string move, int ticks)
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build(), moves: [move]);
        var enemy = w.Spawn(Build(), 4000);
        var rod = w.Spawn(Build() with { Ability = "lightningrod" }, 0, 5000, team: 0);
        w.Step(new FrameInput(Skill: 0, Aim: new(4000, 0)));
        w.Run(ticks - 1);
        Assert.Equal(1, rod.Build.Stages.Spa);
        Assert.Equal(rod.MaxHp, rod.Hp);
        Assert.Equal(enemy.MaxHp, enemy.Hp);
    }

    [Theory]
    [InlineData(Weather.Clear, 75)]
    [InlineData(Weather.Sun, 93)]
    [InlineData(Weather.Rain, 75)]
    public void ThunderWarnsThenStrikesAndRainTracks(Weather weather, int impact)
    {
        var w = new BattleWorld(Data) { Weather = weather };
        w.Spawn(Build(), moves: ["thunder"]);
        var b = w.Spawn(Build(), 5000);
        w.Step(new FrameInput(Skill: 0, Aim: new(5000, 0)));
        w.Run(38);
        Assert.Contains(w.Events, e => e.Action == "warn");
        for (int i = 40; i < impact; i++) w.Step([default, new(Z: weather == Weather.Rain ? 1000 : 0)]);
        Assert.Equal(b.MaxHp, b.Hp);
        w.Step();
        Assert.True(b.Hp < b.MaxHp);
    }

    [Fact]
    public void EarthquakeExpandsOnceAndCanHitAlliesButNotJumpersOrFloaters()
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build(), moves: ["earthquake"]);
        var ally = w.Spawn(Build(), 2000, team: 0);
        var enemy = w.Spawn(Build(), 9000);
        var jumper = w.Spawn(Build(), 5000);
        var flyer = w.Spawn(Build("charizard"), 3000);
        w.Step(new FrameInput(Skill: 0));
        w.Run(35);
        Assert.Equal(ally.MaxHp, ally.Hp);
        w.Step([default, default, default, new(Jump: true)]);
        w.Run(6);
        Assert.True(ally.Hp < ally.MaxHp);
        var hp = ally.Hp;
        Assert.Equal(enemy.MaxHp, enemy.Hp);
        w.Run(20);
        Assert.True(enemy.Hp < enemy.MaxHp);
        Assert.Equal(hp, ally.Hp);
        Assert.Equal(jumper.MaxHp, jumper.Hp);
        Assert.Equal(flyer.MaxHp, flyer.Hp);
    }

    [Fact]
    public void ProtectWinsOnSameTickAndRepeatedGuardDecays()
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build(), moves: ["thunderbolt"]);
        var u = w.Spawn(Build(), 3000, moves: ["protect"]);
        w.Step(new FrameInput(Skill: 0));
        w.Run(24);
        w.Step([default, new(Skill: 0)]);
        w.Run(3);
        Assert.Equal(u.MaxHp, u.Hp);
        Assert.Equal(60, u.Skills.ShieldTicks);
        w.Run(225);
        w.Step([default, new(Skill: 0)]);
        w.Run(3);
        Assert.InRange(u.Skills.ShieldTicks, 1, 59);
        Assert.True(u.Skills.Cooldown(0) > 225);
        w.Step([], [new(0, 1, "feint")]);
        Assert.Equal(0, u.Skills.ShieldTicks);
        Assert.True(u.Skills.StunTicks > 0);
    }

    [Theory]
    [InlineData(5500, true)]
    [InlineData(7100, false)]
    public void UturnOnlyReplacesSlotOnLandedDash(int x, bool hit)
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(), moves: ["uturn"]);
        var enemy = w.Spawn(Build(), x);
        w.PreselectPivot(0, Build("eevee"), "tackle");
        w.Step(new FrameInput(Skill: 0));
        w.Run(23);
        Assert.Equal(hit, enemy.Hp < enemy.MaxHp);
        Assert.Equal(hit ? "eevee" : "snorlax", w.Units[0].Build.Species.Id);
        Assert.Equal(hit ? 5500 : 7000, w.Units[0].Position.X);
        Assert.Equal(hit, w.Units[0].IsInvulnerable);
    }

    [Fact]
    public void FlyAvoidsBeamRetargetsThenLandsAfterDive()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(), moves: ["fly"]);
        var b = w.Spawn(Build(), 5000);
        w.Step(new FrameInput(Skill: 0, Aim: new(4000, 0)));
        w.Run(14);
        Assert.True(u.Skills.HighAir);
        w.Step([new(Aim: new(5000, 0))], [new(1, 0, "thunderbolt")]);
        Assert.Equal(u.MaxHp, u.Hp);
        w.Run(88);
        Assert.Equal(b.MaxHp, b.Hp);
        w.Step();
        Assert.False(u.Skills.HighAir);
        Assert.Equal(new Position(5000, 0, 0), u.Position);
        Assert.True(b.Hp < b.MaxHp);
    }

    [Fact]
    public void AntiAirKnocksDownAndDoublesDamage()
    {
        var w = new BattleWorld(Data);
        var a = w.Spawn(Build(), moves: ["fly"]);
        w.Spawn(Build(), 5000);
        var b = w.Spawn(Build());
        w.Step(new FrameInput(Skill: 0));
        w.Run(14);
        var ctx = new DamageContext(100, false);
        w.Step([], [new(1, 0, "thunder", ctx), new(1, 2, "thunder", ctx)]);
        Assert.False(a.Skills.HighAir);
        Assert.Null(a.Skills.Cast);
        Assert.Equal(2 * (b.MaxHp - b.Hp), a.MaxHp - a.Hp);
    }
}
