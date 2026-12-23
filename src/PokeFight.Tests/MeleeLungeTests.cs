using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Data;
using Xunit;
using static PokeFight.Tests.SkillFixture;

namespace PokeFight.Tests;

public class MeleeLungeTests
{
    [Fact]
    public void MeleeStrikeLungesToCloseGapAndHitsEnemyBeyondBaseRange()
    {
        var w = new BattleWorld(Data);
        var attacker = w.Spawn(Build("scizor"), 0, moves: ["closecombat"]);
        var defender = w.Spawn(Build("arcanine"), 3800);
        Assert.Equal("melee_strike", Data.Moves["closecombat"].Realtime.Archetype);

        w.Step(new FrameInput(Skill: 0, Aim: new(3800, 0)));
        bool sawLunge = false;
        bool sawHit = false;
        for (int i = 0; i < 80; i++)
        {
            w.Step();
            if (w.Events.Any(e => e.Slot == 0 && e.Action == "lunge")) sawLunge = true;
            if (w.Events.Any(e => e.Slot == 0 && e.Action == "hit")) { sawHit = true; break; }
        }
        Assert.True(sawLunge);
        Assert.True(sawHit);
        Assert.True(attacker.Position.X > 1500);
        Assert.True(attacker.Position.X < defender.Position.X);
        Assert.True(defender.Hp < defender.MaxHp);
    }

    [Fact]
    public void MeleeStrikeDoesNotOvershootAlreadyCloseTarget()
    {
        var w = new BattleWorld(Data);
        var attacker = w.Spawn(Build("scizor"), 0, moves: ["tackle"]);
        var defender = w.Spawn(Build("arcanine"), 1450);

        w.Step(new FrameInput(Skill: 0, Aim: new(1450, 0)));
        bool sawHit = false;
        for (int i = 0; i < 80; i++)
        {
            w.Step();
            if (w.Events.Any(e => e.Slot == 0 && e.Action == "hit")) { sawHit = true; break; }
        }
        Assert.True(sawHit);
        Assert.True(attacker.Position.X < defender.Position.X);
        Assert.InRange(defender.Position.X - attacker.Position.X, Arena.Radius * 2, 1450);
    }

    [Fact]
    public void MeleeLungeStopsBeforeArenaCover()
    {
        var map = ArenaMaps.Get(ArenaId.Ruins);
        var w = new BattleWorld(Data, map);
        var obstacle = map.Obstacles[0];
        int centerZ = (obstacle.MinZ + obstacle.MaxZ) / 2;
        int startX = obstacle.MinX - Arena.Radius - 1500;
        var attacker = w.Spawn(Build("scizor"), startX, centerZ, moves: ["tackle"]);
        w.Spawn(Build("arcanine"), obstacle.MaxX + Arena.Radius + 500, centerZ);

        w.Step(new FrameInput(Skill: 0, Aim: new(obstacle.MaxX + 2000, centerZ)));
        w.Run(60);
        Assert.True(attacker.Position.X <= obstacle.MinX - Arena.Radius + 10);
    }

    [Fact]
    public void PriorityMeleeStrikeLungesFurtherWhenNoTargetIsAhead()
    {
        var w1 = new BattleWorld(Data);
        var normal = w1.Spawn(Build("scizor"), 0, moves: ["tackle"]);
        w1.Spawn(Build("arcanine"), -8000);
        w1.Step(new FrameInput(Skill: 0, Aim: new(5000, 0)));
        w1.Run(60);

        var w2 = new BattleWorld(Data);
        var priority = w2.Spawn(Build("scizor"), 0, moves: ["bulletpunch"]);
        w2.Spawn(Build("arcanine"), -8000);
        w2.Step(new FrameInput(Skill: 0, Aim: new(5000, 0)));
        w2.Run(60);

        Assert.True(priority.Position.X > normal.Position.X);
    }
}
