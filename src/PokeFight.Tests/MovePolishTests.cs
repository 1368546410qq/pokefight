using System.Text.Json;
using PokeFight.Core.Combat;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;
using Xunit;
using static PokeFight.Tests.SkillFixture;

namespace PokeFight.Tests;

public class MovePolishTests
{
    [Fact]
    public void EveryMoveOwnsACompleteRankedEffect()
    {
        Assert.Equal(Data.Moves.Count, Data.CustomMoves.Count);
        var ranks = new HashSet<int>();
        var counts = new int[3];
        foreach (var m in Data.Moves.Values)
        {
            MoveDiagnostics.ValidateForBattle(m.Realtime);
            var v = m.Realtime.Vfx;
            Assert.False(string.IsNullOrEmpty(v.GetProperty("texture").GetString()));
            Assert.False(string.IsNullOrEmpty(v.GetProperty("preset").GetString()));
            Assert.StartsWith("#", v.GetProperty("dynamicLightColor").GetString());
            foreach (string key in new[] { "intensity", "durationFrames", "beats", "cameraShake", "hitstopSec" })
                Assert.Equal(JsonValueKind.Number, v.GetProperty(key).ValueKind);
            int rank = v.GetProperty("rank").GetInt32();
            Assert.InRange(rank, 1, Data.Moves.Count);
            Assert.True(ranks.Add(rank));
            counts[v.GetProperty("batch").GetInt32() - 1]++;
        }
        Assert.Equal(new[] { 100, 570, 281 }, counts);
        Assert.Equal(1, Data.Moves["protect"].Realtime.Vfx.GetProperty("rank").GetInt32());
    }

    [Theory]
    [InlineData("hitstopSec", "0.2")]
    [InlineData("cameraShake", "-1")]
    [InlineData("beats", "1.5")]
    [InlineData("texture", "\"../bad.png\"")]
    [InlineData("dynamicLightColor", "\"#123xyz\"")]
    public void MalformedFeedbackIsRejectedBeforeHotReload(string key, string json)
    {
        var edited = Data.Moves["protect"].Realtime with
        {
            Vfx = JsonSerializer.Deserialize<JsonElement>("{\"" + key + "\":" + json + "}")
        };
        Assert.Contains(key, Assert.Throws<InvalidDataException>(() => MoveDiagnostics.ValidateForBattle(edited)).Message);
    }

    [Fact]
    public void HitsAreIndexedPerFrameAndTrackIndividualCriticalStrikes()
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build(), moves: ["surgingstrikes"]);
        var victim = w.Spawn(Build("arcanine"), 1500);
        w.Step(new FrameInput(Skill: 0, Aim: new(1500, 0)));
        w.Run(26);
        int n = 0, total = 0;
        for (int i = 0; i < w.Events.Count; i++)
        {
            if (w.Events[i].Action != "hit") continue;
            Assert.Equal(new HitDetail(true, 2, "Water", n++, 3), w.HitAt(i));
            total += w.Events[i].Damage;
        }
        Assert.Equal(3, n);
        Assert.Equal(victim.MaxHp - victim.Hp, total);
        w.Step();
        Assert.Equal(default, w.HitAt(0));
    }

    [Fact]
    public void EveryAttackCanGenerateARealImpactUnderItsPrerequisites()
    {
        var missed = new List<string>();
        foreach (var move in Data.Moves.Values.Where(m => m.Base.Category != "Status"))
        {
            string id = move.Id;
            var w = new BattleWorld(Data);
            w.Spawn(Build() with { Item = id is "naturalgift" or "fling" ? "oranberry" : "" },
                moves: [id, "stockpile"]);
            var foe = w.Spawn(Build("arcanine"), 1450);
            if (id == "snore") w.TryInflict(0, MajorStatus.Sleep);
            if (id == "dreameater") w.TryInflict(1, MajorStatus.Sleep);
            if (id == "endeavor") w.Step(hits: [new(1, 0, "ruination")]);
            if (id == "spitup") { w.Step(new FrameInput(Skill: 1)); w.Run(75); }
            bool hit = false;
            for (int tick = 0; tick < 200; tick++)
            {
                bool provoke = tick == 12 && id is "suckerpunch" or "counter" or "mirrorcoat" or "comeuppance" or "bide" or "metalburst";
                w.Step([new(Skill: tick == 0 ? 0 : null, Aim: new(1450, 0))],
                    provoke ? [new(1, 0, id == "mirrorcoat" ? "watergun" : "tackle")] : []);
                for (int i = 0; i < w.Events.Count; i++)
                {
                    var e = w.Events[i];
                    if (e.Slot != 0 || e.MoveId != id || e.Action != "hit") continue;
                    Assert.True(foe.Hp < foe.MaxHp && e.Damage > 0 && w.HitAt(i).Effectiveness > 0, id);
                    hit = true;
                }
                if (hit) break;
            }
            if (!hit) missed.Add(id);
        }
        Assert.True(missed.Count == 0, string.Join(", ", missed));
    }

    [Fact]
    public void ImmunityAndMissEmitNoDamage()
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build(), moves: ["thunderbolt"]);
        var u = w.Spawn(Build("diglett"), 2000);
        var other = w.Spawn(Build(), -2000);
        w.Step(new FrameInput(Skill: 0, Aim: new(2000, 0)));
        w.Run(28);
        Assert.Contains(w.Events, e => e.Action == "apply_damage");
        Assert.DoesNotContain(w.Events, e => e.Action == "hit");
        Assert.Equal(u.MaxHp, u.Hp);
        Assert.Equal(other.MaxHp, other.Hp);
    }

    [Theory]
    [InlineData("dig", "earthquake")]
    [InlineData("dive", "surf")]
    [InlineData("phantomforce", null)]
    public void HiddenStatesAreSelectiveAndEndAtLanding(string move, string? exception)
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(), moves: [move]);
        w.Spawn(Build(), 3000);
        w.Step(new FrameInput(Skill: 0, Aim: new(3000, 0)));
        w.Run(15);
        Assert.True(u.Skills.Vanished);
        w.Step(hits: [new(1, 0, "tackle")]);
        Assert.Equal(u.MaxHp, u.Hp);
        if (exception != null)
        {
            w.Step(hits: [new(1, 0, exception)]);
            Assert.True(u.Hp < u.MaxHp);
        }
        w.Run(100);
        Assert.False(u.Skills.Vanished);
        Assert.False(u.Skills.Burrowed);
        Assert.Null(u.Skills.Cast);
    }

    [Fact]
    public void CounterReturnsActualDamageToTheAttacker()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(), moves: ["counter"]);
        var decoy = w.Spawn(Build(), 2000);
        var attacker = w.Spawn(Build(), -2000);
        w.Step([new(Skill: 0, Aim: new(2000, 0))], [new(2, 0, "tackle")]);
        w.Run(95);
        Assert.Equal(decoy.MaxHp, decoy.Hp);
        Assert.True(attacker.Hp < attacker.MaxHp);
        Assert.Equal(2 * (u.MaxHp - u.Hp), attacker.MaxHp - attacker.Hp);
    }

    [Fact]
    public void DrainRecoilAndRecoveryUseHealthActuallyLost()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(), moves: ["recover"]);
        var target = w.Spawn(Build());
        w.Step(hits: [new(1, 0, "dragonrage")]);
        Assert.Equal(40, u.MaxHp - u.Hp);
        w.Step(hits: [new(0, 1, "absorb")]);
        Assert.Equal((target.MaxHp - target.Hp) / 2, w.Events.Single(e => e.Action == "heal").Damage);
        int hp = u.Hp, old = target.Hp;
        w.Step(hits: [new(0, 1, "doubleedge")]);
        Assert.Equal((old - target.Hp) / 3, hp - u.Hp);
        w.Step(new FrameInput(Skill: 0));
        w.Run(60);
        Assert.Equal(u.MaxHp, u.Hp);
    }

    [Fact]
    public void ContactWithSpikyShieldDoesNotCountAsAHit()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build(), moves: ["spikyshield"]);
        var attacker = w.Spawn(Build(), 1000);
        w.Step(new FrameInput(Skill: 0));
        w.Run(5);
        w.Step(hits: [new(1, 0, "tackle")]);
        Assert.Equal(u.MaxHp, u.Hp);
        Assert.Equal(attacker.MaxHp / 8, attacker.MaxHp - attacker.Hp);
        Assert.DoesNotContain(w.Events, e => e.Action == "hit");
    }

    [Fact]
    public void SeedTicksAndRapidSpinStopsIt()
    {
        var w = new BattleWorld(Data);
        var u = w.Spawn(Build());
        var target = w.Spawn(Build(), 1500);
        w.Step(hits: [new(1, 0, "seismictoss"), new(0, 1, "leechseed")]);
        int before = u.Hp;
        w.Run(120);
        Assert.True(u.Hp > before);
        Assert.Equal(target.MaxHp / 8, target.MaxHp - target.Hp);
        w.Step(hits: [new(1, 0, "rapidspin")]);
        before = target.Hp;
        w.Run(120);
        Assert.Equal(before, target.Hp);
    }

    [Theory]
    [InlineData("naturepower", Terrain.Electric, "thunderbolt")]
    [InlineData("naturepower", Terrain.Grassy, "energyball")]
    [InlineData("naturepower", Terrain.Misty, "moonblast")]
    [InlineData("naturepower", Terrain.Psychic, "psychic")]
    [InlineData("naturepower", Terrain.None, "triattack")]
    public void CalledAttackInheritsAimAndEmitsItsOwnEffect(string caller, Terrain terrain, string expected)
    {
        var w = new BattleWorld(Data) { Terrain = terrain };
        var u = w.Spawn(Build(), moves: [caller]);
        w.Spawn(Build(), 1400);
        w.Step(new FrameInput(Skill: 0, Aim: new(1400, 0)));
        w.Run(u.Skills.Cast!.ChargeTicks - 1);
        Assert.Contains(w.Events, e => e.MoveId == expected && e.Action == "hit");
        Assert.True(u.Skills.Cooldown(0) > 0);
    }

    [Fact]
    public void MagicCoatReflectsTheStatusOnce()
    {
        var w = new BattleWorld(Data);
        var a = w.Spawn(Build(), moves: ["magiccoat"]);
        var b = w.Spawn(Build(), 1400);
        w.Step(new FrameInput(Skill: 0));
        w.Run(32);
        w.Step(hits: [new(1, 0, "toxic")]);
        Assert.Equal(MajorStatus.None, a.Build.Status);
        Assert.Equal(MajorStatus.Toxic, b.Build.Status);
        w.Step(hits: [new(1, 0, "toxic")]);
        Assert.Equal(MajorStatus.Toxic, a.Build.Status);
    }

    [Fact]
    public void TrickExchangesBothItemsAndKnockOffRemovesOnlyTheTargetsItem()
    {
        var w = new BattleWorld(Data);
        var a = w.Spawn(Build() with { Item = "leftovers" });
        var b = w.Spawn(Build() with { Item = "choiceband" }, 1400);
        w.Step(hits: [new(0, 1, "trick")]);
        Assert.Equal("choiceband", a.Build.Item);
        Assert.Equal("leftovers", b.Build.Item);
        w.Step(hits: [new(0, 1, "knockoff")]);
        Assert.Equal("", b.Build.Item);
        Assert.Equal("choiceband", a.Build.Item);
    }

    [Fact]
    public void AlternativeStatsAndFreezeDryUseTheirOwnRules()
    {
        var f = new DamageFormula(Data);
        var a = Build();
        var b = Build("blastoise");
        var boosted = a with { Stages = new(Def: 3) };
        var strong = b with { Stages = new(Atk: 3, Spd: 3) };
        int Damage(string id, Combatant source, Combatant target) => f.Calculate(source, target, Data.Moves[id]);
        Assert.True(Damage("bodypress", boosted, b) > Damage("bodypress", a, b));
        Assert.True(Damage("foulplay", a, strong) > Damage("foulplay", a, b));
        Assert.Equal(Damage("psyshock", a, strong), Damage("psyshock", a, b));
        Assert.Equal(2, f.Effectiveness(Data.Moves["freezedry"].Base, b, Weather.Clear));
    }
}
