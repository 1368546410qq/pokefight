using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Formulas;
using Xunit;
using static PokeFight.Tests.SkillFixture;

namespace PokeFight.Tests;

public class SkillInteractionTests
{
    [Fact]
    public void WallBehindAttackerForcesSafeSideBlink()
    {
        var w = new BattleWorld(Data, new Arena(6000));
        var defender = w.Spawn(Build(), moves: ["suckerpunch"]);
        var attacker = w.Spawn(Build(), -5650);
        w.Step(new FrameInput(Skill: 0));
        w.Run(7);
        w.Step([], [new(1, 0, "tackle")]);
        Assert.InRange(defender.Position.X, -5650, -4650);
        Assert.True(Math.Abs(defender.Position.Z) >= 700);
        Assert.True(attacker.Hp < attacker.MaxHp);
    }

    [Fact]
    public void CooldownOnlyIncreasesWhenPressureIsTargeted()
    {
        var w = new BattleWorld(Data);
        var a = w.Spawn(Build(), moves: ["thunderbolt"]);
        var b = w.Spawn(Build(), 0, 2000, team: 0, moves: ["thunderbolt"]);
        w.Spawn(Build() with { Ability = "pressure" }, 5000);
        w.Step([new(Skill: 0), new(Skill: 0)]);
        w.Run(28);
        Assert.InRange(a.Skills.Cooldown(0), 203, 225);
        Assert.Equal(150, b.Skills.Cooldown(0));
    }

    [Fact]
    public void RecoveryCancelCannotEraseFlyLanding()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(), moves: ["fly", "protect"]);
        w.Spawn(Build(), 5000);
        w.Step(new FrameInput(Skill: 0, Aim: new(5000, 0)));
        w.Run(15);
        w.Step(new FrameInput(Skill: 1));
        Assert.True(u.Skills.HighAir);
        w.Run(88);
        Assert.False(u.Skills.HighAir);
        Assert.Equal(5000, u.Position.X);
    }

    [Fact]
    public void ProtectCanInterruptLightRecoveryAndMaxMoveDealsQuarterDamage()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(), moves: ["tackle", "protect"]);
        w.Spawn(Build(), 5000);
        var unguarded = w.Spawn(Build(), 6000);
        w.Step(new FrameInput(Skill: 0));
        w.Run(26);
        w.Step(new FrameInput(Skill: 1));
        w.Run(2);
        var ctx = new DamageContext(100, false);
        w.Step([], [new(1, 0, "maxflare", ctx), new(1, 2, "maxflare", ctx)]);
        int damage = u.MaxHp - u.Hp;
        Assert.InRange(damage, 1, 30);
        Assert.InRange(unguarded.MaxHp - unguarded.Hp, damage * 4 - 2, damage * 4 + 2);
    }

    [Fact]
    public void BurrowedUnitIgnoresOrdinaryDamageAndTakesDoubleEarthquake()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build());
        w.Spawn(Build());
        var regular = w.Spawn(Build());
        u.Skills.Burrowed = true;
        var ctx = new DamageContext(100, false);
        w.Step([], [new(1, 0, "tackle"), new(1, 0, "earthquake", ctx), new(1, 2, "earthquake", ctx)]);
        Assert.Equal(2 * (regular.MaxHp - regular.Hp), u.MaxHp - u.Hp);
    }

    [Fact]
    public void BoostedEarthquakeWaveDoesNotExtendPastNineMetresOnItsLastFrame()
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build() with { Stages = new(Accuracy: 1) }, moves: ["earthquake"]);
        var enemy = w.Spawn(Build(), 9250);
        w.Step(new FrameInput(Skill: 0));
        w.Run(60);
        Assert.Equal(enemy.MaxHp, enemy.Hp);
    }

    [Fact]
    public void DefenseInterceptsBeforeCounterAndCounterPrecedesAbsorption()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build() with { Ability = "lightningrod" }, moves: ["protect", "suckerpunch"]);
        var a = w.Spawn(Build(), 2000);
        w.Step(new FrameInput(Skill: 0));
        w.Run(15);
        w.Step(new FrameInput(Skill: 1));
        w.Run(8);
        w.Step([], [new(1, 0, "thunderbolt")]);
        Assert.True(u.Skills.CounterTicks > 0);
        Assert.Equal(a.MaxHp, a.Hp);
        w.Run(40);
        w.Step([], [new(1, 0, "thunderbolt")]);
        Assert.True(a.Hp < a.MaxHp);
        Assert.Equal(0, u.Build.Stages.Spa);
    }

    [Fact]
    public void DiveHitsAtClampedArenaBoundary()
    {
        var w = new BattleWorld(Data, new Arena(5000));
        var u = w.Spawn(Build(), moves: ["fly"]);
        var target = w.Spawn(Build(), 4500);
        w.Step(new FrameInput(Skill: 0, Aim: new(20000, 0)));
        w.Run(104);
        Assert.Equal(4650, u.Position.X);
        Assert.True(target.Hp < target.MaxHp);
    }

    [Fact]
    public void IncomingAttackDuringWindupIsNotParried()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(), moves: ["suckerpunch"]);
        var enemy = w.Spawn(Build(), 3000);
        w.Step([new(Skill: 0)], [new(1, 0, "tackle")]);
        Assert.True(u.Hp < u.MaxHp);
        Assert.Equal(enemy.MaxHp, enemy.Hp);
    }

    [Fact]
    public void MissedOrShieldedPivotCannotSwitch()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(), moves: ["uturn"]);
        w.Spawn(Build(), 3000, moves: ["protect"]);
        w.PreselectPivot(0, Build("eevee"));
        w.Step([new(Skill: 0), new(Skill: 0)]);
        w.Run(23);
        Assert.Same(u, w.Units[0]);
        Assert.Equal(0, u.Skills.PivotTicks);
    }

    [Fact]
    public void HighAirHitQueryAgreesWithWorld()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(), moves: ["fly"]);
        w.Step(new FrameInput(Skill: 0));
        w.Run(14);
        Assert.False(u.CanBeHit(Data.Moves["thunderbolt"].Realtime.Verticality));
        Assert.True(u.CanBeHit(Data.Moves["thunder"].Realtime.Verticality));
    }

    [Fact]
    public void DefenseDoesNotLeakIntoTheNextPivot()
    {
        var w = new BattleWorld(Data);
        var original = w.Spawn(Build(), moves: ["uturn", "protect"]);
        w.Spawn(Build(), 3000);
        w.PreselectPivot(0, Build("eevee"), "uturn");
        w.Step(new FrameInput(Skill: 1));
        w.Run(15);
        w.Step(new FrameInput(Skill: 0));
        w.Run(23);
        Assert.NotSame(original, w.Units[0]);
        w.Step(new FrameInput(Skill: 0));
        w.Run(23);
        Assert.Same(original, w.Units[0]);
        Assert.Equal(0, original.Skills.ShieldTicks);
    }

    [Fact]
    public void DelayedHitUsesTargetPositionAtImpactAndNeverRerollsAccuracy()
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build(), moves: ["thunder"]);
        var enemy = w.Spawn(Build(), 4000);
        w.Step(new FrameInput(Skill: 0, Aim: new(4000, 0)));
        w.Run(38);
        for (int i = 0; i < 36; i++) w.Step([default, new(Z: 1000)]);
        Assert.Equal(enemy.MaxHp, enemy.Hp);
    }

    [Fact]
    public void TrackingProjectileCanBeDodgedAtImpact()
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build(), moves: ["aurasphere"]);
        var enemy = w.Spawn(Build(), 4000);
        w.Step(new FrameInput(Skill: 0));
        w.Run(33);
        w.Step([default, new(X: -1000, Dodge: true)]);
        w.Run(30);
        Assert.Equal(enemy.MaxHp, enemy.Hp);
    }

    [Fact]
    public void PivotDecisionWindowExpiresWithoutSwitching()
    {
        var w = new BattleWorld(Data);
        var unit = w.Spawn(Build(), moves: ["uturn"]);
        w.Spawn(Build(), 4000);
        w.Step(new FrameInput(Skill: 0));
        w.Run(23);
        Assert.Equal(60, unit.Skills.PivotTicks);
        w.Run(60);
        w.PreselectPivot(0, Build("eevee"));
        Assert.Same(unit, w.Units[0]);
    }

    [Fact]
    public void RainLockDoesNotTransferToNewOpponentWhoEntersRangeLate()
    {
        var w = new BattleWorld(Data) { Weather = Weather.Rain };
        w.Spawn(Build(), moves: ["thunder"]);
        var target = w.Spawn(Build(), 12500);
        w.Step(new FrameInput(Skill: 0));
        w.Run(38);
        for (int i = 0; i < 36; i++) w.Step([default, new(X: -1000)]);
        Assert.Equal(target.MaxHp, target.Hp);
    }

    [Fact]
    public void LiveCastsReplayExactlyIncludingPauseAndSeededScatter()
    {
        BattleWorld Create()
        {
            var w = new BattleWorld(Data, seed: 182);
            w.Spawn(Build(), moves: ["thunder", "thunderbolt", "earthquake", "aurasphere"]);
            w.Spawn(Build(), 5000, moves: ["suckerpunch", "protect"]);
            return w;
        }
        var a = Create();
        var b = Create();
        int hits = 0;
        for (int frame = 0; frame < 600; frame++)
        {
            if (frame == 45)
            {
                a.Pause(BattlePhase.TeamPreview, 10);
                b.Pause(BattlePhase.TeamPreview, 10);
            }
            FrameInput[] input = [new(Skill: frame % 110 == 0 ? frame / 110 % 4 : null, Aim: new(5000, 0)),
                new(Skill: frame == 100 ? 0 : frame == 220 ? 1 : null)];
            a.Step(input);
            b.Step(input);
            Assert.Equal(a.Events.ToArray(), b.Events.ToArray());
            hits += a.Events.Count(e => e.Action == "hit");
            Assert.Equal(a.Units.Select(u => (u.Position, u.Hp, u.Build.Paralyzed)),
                b.Units.Select(u => (u.Position, u.Hp, u.Build.Paralyzed)));
        }
        Assert.True(hits >= 2);
    }

    [Fact]
    public void ChargeSpeedBonusIsCappedAndCannotOvertakePriorityMoves()
    {
        var w = new BattleWorld(Data);
        var fast = w.Spawn(Build("regieleki") with { Stages = new(Spe: 6) }, moves: ["thunderbolt"]);
        var normal = w.Spawn(Build(), moves: ["thunderbolt"]);
        var priority = w.Spawn(Build(), moves: ["quickattack"]);
        w.Step([new(Skill: 0), new(Skill: 0), new(Skill: 0)]);
        Assert.Equal(26, fast.Skills.Cast!.ChargeTicks);
        Assert.Equal(29, normal.Skills.Cast!.ChargeTicks);
        Assert.True(priority.Skills.Cast!.ChargeTicks < fast.Skills.Cast.ChargeTicks);
    }
}
