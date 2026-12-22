using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;
using PokeFight.Tools;
using Xunit;

namespace PokeFight.Tests;

public sealed class SkillSandboxTests
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "data");
    private static readonly DataRegistry Data = DataRegistry.Load(Root);

    [Fact]
    public void AllRegisteredFormsCanBeSelectedWithoutLearnsetOrFormRestrictions()
    {
        foreach (string id in Data.Species.Keys)
        {
            var lab = new SkillSandbox(Data, ArenaId.League, id, id, ["thunder"], "protect");
            lab.Step(new(Skill: 0));
            Assert.All(lab.World.Units, unit => Assert.Equal(id, unit.Build.Species.Id));
        }
    }

    [Fact]
    public void EveryRegisteredMoveCanBeEquippedAndRunToRecovery()
    {
        foreach (var move in Data.Moves.Values)
        {
            var lab = new SkillSandbox(Data, ArenaId.League, "absol", "arcanine", [move.Id], "protect");
            var skills = lab.World.Units[0].Skills;
            if (move.Id is "sleeptalk" or "snore") Assert.True(lab.World.TryInflict(0, MajorStatus.Sleep));
            lab.Step(new(Skill: 0, Aim: new(3000, 0)));
            Assert.True(skills.Cast?.Move == move || lab.World.Events.Any(e => e.MoveId == move.Id), move.Id);
            int budget = (int)Math.Ceiling(move.Realtime.Timeline[^1].GetProperty("atSec").GetDouble() * 60) + 60;
            while (budget-- > 0 && skills.Cast != null) lab.Step();
            Assert.True(skills.Cast == null, move.Id);
            Assert.Equal(0, skills.Cooldown(0));
        }
    }

    [Fact]
    public void FreeCooldownDoesNotBypassCastingOrChangeNormalBattles()
    {
        var lab = new SkillSandbox(Data, ArenaId.League, "absol", "arcanine", ["thunder", "protect"], "protect");
        lab.World.Weather = Weather.Rain;
        lab.Step(new(Skill: 0));
        var skills = lab.World.Units[0].Skills;
        Assert.True(skills.Cast!.Wheel.Shape.AutoLock);
        var first = skills.Cast;
        lab.Step(new(Skill: 1));
        Assert.Same(first, skills.Cast);
        for (int i = 0; i < 100; i++) lab.Step();
        Assert.Equal(0, skills.Cooldown(0));
        lab.SetFreeCooldowns(false);
        lab.Step(new(Skill: 0));
        for (int i = 0; i < 50; i++) lab.Step();
        Assert.True(skills.Cooldown(0) > 0);
        lab.SetFreeCooldowns(true);
        Assert.Equal(0, skills.Cooldown(0));
        var match = new BattleWorld(Data);
        var unit = match.Spawn(new(Data.Species["absol"], Data.Natures["hardy"]), moves: ["protect"]);
        match.Step(new FrameInput(Skill: 0));
        for (int i = 0; i < 20; i++) match.Step();
        Assert.True(unit.Skills.Cooldown(0) > 0);
    }

    private sealed class Batch : IDisposable
    {
        private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("pokefight-batch-");
        public string DataRoot => Path.Combine(_temp.FullName, "data");
        public string Custom => Path.Combine(DataRoot, "custom_moves");
        public readonly string Input;
        public Batch()
        {
            Input = Directory.CreateDirectory(Path.Combine(_temp.FullName, "input")).FullName;
            var generated = Directory.CreateDirectory(Path.Combine(DataRoot, "generated"));
            foreach (var file in Directory.GetFiles(Path.Combine(Root, "generated"), "*.json"))
                File.Copy(file, Path.Combine(generated.FullName, Path.GetFileName(file)));
        }
        public string Import(string json, bool apply = true, bool merge = false, bool design = false)
        {
            File.WriteAllText(Path.Combine(Input, "moves.json"), json);
            var log = new StringWriter();
            MoveBatch.Run(Input, DataRoot, apply, merge, design, log);
            return log.ToString();
        }
        public void Dispose() => _temp.Delete(true);
    }

    [Fact]
    public void PreviewImportReloadAndCastWithNoSecondWrite()
    {
        using var batch = new Batch();
        const string json = """
        [{"id":"thunderbolt","overrides":{"effectivePP":10,"chargeTimeSec":0.2}},
         {"id":"tackle","targeting":{"range":5}}]
        """;
        Assert.Contains("PREVIEW 2/2", batch.Import(json, false));
        Assert.False(Directory.Exists(batch.Custom));
        Assert.Contains("APPLIED 2/2", batch.Import(json));
        Assert.Contains("APPLIED 0/2", batch.Import(json));
        var data = DataRegistry.Load(batch.DataRoot);
        Assert.Equal(2, data.CustomMoves.Count);
        Assert.Equal(5, data.Moves["tackle"].Targeting.Range);
        var lab = new SkillSandbox(data, ArenaId.League, "snorlax", "arcanine", ["thunderbolt"], "protect");
        lab.SetFreeCooldowns(false);
        lab.Step(new(Skill: 0, Aim: new(3000, 0)));
        for (int i = 1; i < 12; i++) lab.Step();
        Assert.Contains(lab.World.Events, e => e.Action == "hit");
        Assert.Equal(360, lab.World.Units[0].Skills.Cooldown(0));
    }

    [Fact]
    public void ExplicitDesignMergeKeepsOriginalPathAndScript()
    {
        using var batch = new Batch();
        Directory.CreateDirectory(batch.Custom);
        string custom = Path.Combine(batch.Custom, "my-move.json");
        File.Copy(Path.Combine(Root, "custom_moves", "aurasphere.json"), custom);
        const string json = """{"aurasphere":{"mode":"auto_lock_range","range":13,"note":"text","cooldownSec":2}}""";
        Assert.Throws<InvalidDataException>(() => batch.Import(json, design: true));
        Assert.Contains("note skipped", batch.Import(json, merge: true, design: true));
        var move = DataRegistry.Load(batch.DataRoot).Moves["aurasphere"];
        Assert.Equal(13, move.Targeting.Range);
        Assert.Equal(2, move.CooldownSec);
        Assert.Equal("launch", move.Realtime.Timeline[1].GetProperty("action").GetString());
        Assert.DoesNotContain("note", File.ReadAllText(custom));
        Assert.Single(Directory.GetFiles(batch.Custom));
    }

    [Fact]
    public void FailedPublishRollsBackNewAndMergedFiles()
    {
        using var batch = new Batch();
        Directory.CreateDirectory(Path.Combine(batch.Custom, "thunder.json"));
        string existing = Path.Combine(batch.Custom, "tackle.json");
        string original = """{"id":"tackle","cooldownSec":2}""";
        File.WriteAllText(existing, original);
        var error = Record.Exception(() => batch.Import("""
            [{"id":"tackle","cooldownSec":4},{"id":"pound","cooldownSec":1},{"id":"thunder","cooldownSec":2}]
            """, merge: true));
        Assert.True(error is IOException or UnauthorizedAccessException);
        Assert.Equal(original, File.ReadAllText(existing));
        Assert.Single(Directory.GetFiles(batch.Custom));
        Assert.False(File.Exists(Path.Combine(batch.DataRoot, ".move-import.lock")));
    }

    [Theory]
    [InlineData("""{"id":"../escape"}""")]
    [InlineData("""{"id":"tackle","targeting":{"raduis":1}}""")]
    [InlineData("""{"id":"tackle","overrides":{"priority":8}}""")]
    [InlineData("""{"id":"tackle","priority":1,"priority":2}""")]
    [InlineData("""{"id":"tackle","timeline":[{"atSec":1,"action":"apply_damage"}]}""")]
    [InlineData("""{"id":"tackle","timeline":[{"atSec":1,"action":"launch"},{"atSec":2,"action":"end_recovery"}]}""")]
    [InlineData("""{"id":"tackle","timeline":[{"atSec":1,"action":"invented"},{"atSec":2,"action":"end_recovery"}]}""")]
    [InlineData("""{"id":"tackle","verticality":{"bonusAgainstStates":[{}]}}""")]
    [InlineData("""{"id":"thunder","targeting":{"range":10}}""")]
    public void InvalidBatchDoesNotPublishEvenValidRows(string bad)
    {
        using var batch = new Batch();
        File.WriteAllText(Path.Combine(batch.Input, "a.json"), """{"id":"thunder","cooldownSec":2}""");
        var error = Assert.Throws<InvalidDataException>(() => batch.Import(bad));
        Assert.Contains("moves.json", error.Message);
        Assert.False(Directory.Exists(batch.Custom));
    }
}
