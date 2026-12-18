using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Formulas;
using Xunit;
using static PokeFight.Tests.BattleData;

namespace PokeFight.Tests;

public class MovementTests
{
    private static void Run(BattleWorld world, int ticks, FrameInput input = default)
    {
        for (int i = 0; i < ticks; i++) world.Step(input);
    }

    [Fact]
    public void FixedStepsSupportAnalogueAndNormalizedDiagonalMovement()
    {
        var world = new BattleWorld(Data);
        var straight = world.Spawn(Build("pikachu"));
        var diagonal = world.Spawn(Build("pikachu"));
        var partial = world.Spawn(Build("pikachu"));
        for (int i = 0; i < BattleWorld.TickRate; i++)
            world.Step([new(X: 1000), new(X: 1000, Z: -1000), new(Z: 500)]);
        Assert.Equal(60, world.Tick);
        Assert.Equal(1, world.Tick * BattleWorld.DeltaSeconds);
        Assert.Equal(straight.Position.X, partial.Position.Z * 2);
        Assert.Equal(diagonal.Position.X, -diagonal.Position.Z);
        Assert.InRange(diagonal.Position.X * Math.Sqrt(2), straight.Position.X * 0.98, straight.Position.X);
    }

    [Fact]
    public void SprintConsumesAndRecoversStaminaWithoutGoingNegative()
    {
        var world = new BattleWorld(Data, new Arena(100000));
        var unit = world.Spawn(Build("pikachu"));
        var sprint = new FrameInput(X: 1000, Sprint: true);
        world.Step(sprint);
        int sprintStep = unit.Position.X;
        Run(world, 239, sprint);
        Assert.Equal(0, unit.Stamina);
        int x = unit.Position.X;
        world.Step(sprint with { Dodge = true });
        Assert.False(unit.IsSprinting);
        Assert.False(unit.IsDodging);
        Assert.Equal(15, unit.Stamina);
        Assert.Equal((unit.Position.X - x) * 1.5, sprintStep);
        Run(world, 79, sprint);
        Assert.Equal(PokemonEntity.MaxStamina / 5, unit.Stamina);
        world.Step(sprint);
        Assert.True(unit.IsSprinting);
        Run(world, 450);
        Assert.Equal(PokemonEntity.MaxStamina, unit.Stamina);
    }

    [Fact]
    public void SpeedRespondsToNatureStageAndParalysis()
    {
        int Step(Combatant build)
        {
            var w = new BattleWorld(Data);
            var u = w.Spawn(build);
            w.Step(new FrameInput(X: 1000));
            return u.Position.X;
        }
        var c = Build("pikachu");
        Assert.True(Step(Build("pikachu", "timid")) > Step(c));
        Assert.True(Step(c with { Stages = new(Spe: -2) }) < Step(c));
        Assert.Equal(Step(c) / 2, Step(c with { Paralyzed = true }));
    }

    [Fact]
    public void JumpAvoidsGroundHitsOnTakeoffAndAtPeakButNotOnLanding()
    {
        var world = new BattleWorld(Data);
        var target = world.Spawn(Build("eevee"));
        world.Spawn(Build("garchomp"));
        var hit = new HitRequest(1, 0, "earthquake", new());
        var jump = new FrameInput(Jump: true);
        world.Step([jump], [hit]);
        Assert.Equal(target.MaxHp, target.Hp);
        Assert.True(target.IsAirborne);
        Run(world, 16, jump);
        int before = target.Position.Y;
        world.Step([jump], [hit]);
        Assert.Equal(target.MaxHp, target.Hp);
        Assert.True(target.Position.Y > before);
        Assert.True(target.CanBeHit(Data.Moves["flamethrower"].Realtime.Verticality));
        world.Step(jump);
        Assert.Equal(before, target.Position.Y);
        Run(world, 16, jump);
        Assert.True(target.IsAirborne);
        world.Step([jump], [hit]);
        Assert.Equal(0, target.Position.Y);
        Assert.False(target.IsAirborne);
        Assert.True(target.Hp < target.MaxHp);
        world.Step(jump);
        Assert.False(target.IsAirborne);
    }

    [Fact]
    public void FlyingAndLevitateHoverAndGetOnlyOneExtraJump()
    {
        var w = new BattleWorld(Data);
        var flyer = w.Spawn(Build("charizard"));
        var levitate = w.Spawn(Build("rotom") with { Ability = "levitate" });
        var heavy = w.Spawn(Build("snorlax"));
        var normal = w.Spawn(Build("eevee"));
        var ground = Data.Moves["earthquake"].Realtime.Verticality;
        Assert.False(flyer.CanBeHit(ground));
        Assert.False(levitate.CanBeHit(ground));
        Assert.True(flyer.Position.Y > levitate.Position.Y);
        FrameInput jump = new(Jump: true);
        w.Step([jump, jump, jump, jump]);
        Run(w, 13);
        Assert.True(heavy.Position.Y < normal.Position.Y);
        Run(w, 8);
        int firstPeak = flyer.Position.Y;
        w.Step([jump, jump, jump, jump]);
        Run(w, 21);
        Assert.True(flyer.Position.Y > firstPeak);
        Assert.False(normal.IsAirborne);
        Assert.False(heavy.IsAirborne);
        int secondPeak = flyer.Position.Y;
        w.Step(jump);
        Assert.True(flyer.Position.Y < secondPeak);
        // From the first apex, height above hover is 2420 + 220t - 5t² mm.
        Run(w, 30);
        Assert.True(flyer.IsJumping);
        Assert.Equal(600 + 2420 + 220 * 53 - 5 * 53 * 53, flyer.Position.Y);
        w.Step();
        Assert.False(flyer.IsJumping);
        Assert.Equal(600, flyer.Position.Y);
        Assert.True(flyer.IsAirborne);
        Assert.Equal(400, levitate.Position.Y);
    }

    [Fact]
    public void DodgeLocksDirectionAndProtectsExactlyFifteenTicks()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build("eevee"));
        w.Spawn(Build("pikachu"));
        HitRequest hit = new(1, 0, "tackle", new());
        FrameInput dodge = new(Z: -1000, Dodge: true);
        w.Step([dodge], [hit]);
        Assert.Equal(4200, u.Stamina);
        Assert.Equal(72, u.CooldownRemaining);
        Run(w, 9, new(X: 1000, Dodge: true));
        Assert.Equal(new Position(0, 0, -3000), u.Position);
        Run(w, 4);
        w.Step([], [hit]);
        Assert.True(u.IsInvulnerable);
        Assert.Equal(u.MaxHp, u.Hp);
        w.Step([dodge], [hit]);
        Assert.False(u.IsInvulnerable);
        Assert.True(u.Hp < u.MaxHp);
        Run(w, 56);
        Assert.Equal(1, u.CooldownRemaining);
        w.Step(dodge);
        Assert.True(u.IsInvulnerable);
        Run(w, 80, dodge);
        Assert.False(u.IsInvulnerable);
    }

    [Theory]
    [InlineData(BattlePhase.TeamPreview)]
    [InlineData(BattlePhase.FaintSwitchPause)]
    public void PausedFramesFreezeMotionHealthAndTimers(BattlePhase phase)
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build("eevee"));
        w.Step(new FrameInput(Dodge: true));
        var before = (u.Position, u.Stamina, u.CooldownRemaining, u.InvulnerabilityRemaining);
        w.Pause(phase, 210);
        Run(w, 210, new(X: -1000, Sprint: true));
        Assert.Equal(BattlePhase.Active, w.Phase);
        Assert.Equal(before, (u.Position, u.Stamina, u.CooldownRemaining, u.InvulnerabilityRemaining));
        w.Step();
        Assert.NotEqual(before.Position, u.Position);
    }

    [Fact]
    public void LowCoverBlocksWalkingAndDodgeButCanBeJumpedAndLandedOn()
    {
        var w = new BattleWorld(Data, new Arena(5000, new Obstacle(1000, 2100, -500, 500, 650)));
        var unit = w.Spawn(Build("pikachu"));
        FrameInput right = new(X: 1000);
        w.Step(right with { Dodge = true });
        Run(w, 15, right);
        Assert.Equal(650, unit.Position.X);
        w.Step(right with { Jump = true });
        Run(w, 12, right);
        Run(w, 23);
        Assert.Equal(650, unit.Position.Y);
        Assert.False(unit.IsJumping);
        Run(w, 60, right);
        Assert.Equal(new Position(4650, 0, 0), unit.Position);
    }

    [Fact]
    public void WorldAppliesDamageAfterMovementAndStopsAtZeroHp()
    {
        var w = new BattleWorld(Data, durabilityPercent: 250);
        var attacker = w.Spawn(Build("charizard"));
        var target = w.Spawn(Build("venusaur"));
        var fire = new HitRequest(0, 1, "flamethrower", new(Roll: 100, Critical: false));
        Assert.Equal(target.Build.Stats.Hp * 5 / 2, target.Hp);
        w.Step([], [fire]);
        Assert.Equal(target.MaxHp - 132, target.Hp);
        w.Step([], [fire, fire, fire]);
        Assert.Equal(0, target.Hp);
        w.Step([default, new(X: 1000)], [new(1, 0, "tackle")]);
        Assert.Equal(0, target.Position.X);
        Assert.Equal(attacker.MaxHp, attacker.Hp);
    }

    [Fact]
    public void GroundedTerrainBonusIsLostOnJumpAndRestoredOnLanding()
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build("pikachu"));
        var target = w.Spawn(Build("blastoise"));
        var bolt = new HitRequest(0, 1, "thunderbolt", new(Roll: 100, Critical: false, Terrain: Terrain.Electric));
        w.Step([new(Jump: true)], [bolt]);
        int airDamage = target.MaxHp - target.Hp;
        Assert.InRange(airDamage, 1, 89);
        Run(w, 34);
        w.Step([], [bolt]);
        Assert.Equal(90, target.MaxHp - target.Hp - airDamage);
    }

    [Fact]
    public void IdenticalSeedsAndInputsReproduceEveryTick()
    {
        BattleWorld Create()
        {
            var w = new BattleWorld(Data, seed: 123);
            w.Spawn(Build("snorlax"));
            w.Spawn(Build("eevee"));
            return w;
        }
        var a = Create();
        var b = Create();
        for (int i = 0; i < 600; i++)
        {
            FrameInput input = new(i % 60 < 30 ? 800 : -800, 100, i % 3 == 0, i % 50 == 0, i % 90 == 0);
            HitRequest[] hits = i % 31 == 0 ? [new(1, 0, "tackle")] : [];
            a.Step([input], hits);
            b.Step([input], hits);
            var left = a.Units[0];
            var right = b.Units[0];
            Assert.Equal((left.Position, left.Hp, left.Stamina, left.CooldownRemaining),
                         (right.Position, right.Hp, right.Stamina, right.CooldownRemaining));
        }
        Assert.InRange(a.Units[0].Hp, 1, a.Units[0].MaxHp - 1);
    }
}
