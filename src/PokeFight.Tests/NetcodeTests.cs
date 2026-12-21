using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Formulas;
using PokeFight.Core.Net;
using PokeFight.Core.Replay;
using PokeFight.Core.Teams;
using PokeFight.Server.Simulation;
using Xunit;
using static PokeFight.Tests.SkillFixture;

namespace PokeFight.Tests;

public class NetcodeTests
{
    private static MatchStart Start()
    {
        var team = new Showdown(Data).Import(Showdown.Starter);
        return new(new(new(), 1234, [team, team], [[TrainerItem.FullRestore], []]), [[0, 1, 2], [0, 1, 2]], 30);
    }

    [Fact]
    public void BinaryInputRoundTripsExactAimButtonsAndSlots()
    {
        ClientInputPacket sample = new(479, new(-1000, 1000, true, true, true, 3, new(70000, -88000), true, 5, 0, 2, 5));
        var packet = BattlePackets.Inputs([sample]);
        Assert.Equal(21, packet.Length);
        Assert.Equal(sample, BattlePackets.ReadInputs(packet).Single());
        ClientInputPacket[] redundant = [new(477, default), new(478, new(Skill: 0)), sample];
        Assert.Equal(redundant, BattlePackets.ReadInputs(BattlePackets.Inputs(redundant)));
        packet[0]++;
        Assert.Throws<InvalidDataException>(() => BattlePackets.ReadInputs(packet));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(21)]
    [InlineData(63)]
    public void MalformedPacketsAreRejected(int length) => Assert.Throws<InvalidDataException>(() => BattlePackets.ReadInputs(new byte[length]));

    [Fact]
    public void BinarySnapshotsKeepEventOrderAndRejectTrailingBytes()
    {
        var world = Start().Begin(Data);
        SkillEvent[] events = [new(0, "suckerpunch", "blink", new(-13, 22), 1), new(1, "thunderbolt", "hit", new(3, 9), 0, 85)];
        Notice notice = new("frames", Frames: [[new(ItemSlot: 0), new(Skill: 3)]], Events: [events], State: MatchState.Read(world), Ack: 9, Delays: [new(1, 2)]);
        var bytes = BattlePackets.Snapshot(notice);
        var decoded = BattlePackets.ReadSnapshot(bytes);
        Assert.Equal(9, decoded.Ack);
        Assert.Equal(notice.State, decoded.State);
        Assert.Equal(notice.Frames![0], decoded.Frames![0]);
        Assert.Equal(events, decoded.Events![0]);
        Assert.Equal(notice.Delays, decoded.Delays);
        Assert.Throws<InvalidDataException>(() => BattlePackets.ReadSnapshot([.. bytes, 0]));
    }

    [Fact]
    public void ServerDeduplicatesRedundantPacketsAndLimitsRewind()
    {
        List<Notice> packets = [];
        var match = new Match(Data, Start().Setup, (i, n) => { if (i == 1) packets.Add(n); });
        for (int i = 0; i < 2; i++) match.Receive(i, new("pick", Picks: [0, 1, 2], Confirm: true));
        match.Input(1, new(1, new(Skill: 1)), 60);
        match.Step();
        match.Input(1, new(1, new(Skill: 1)), 60);
        match.Input(1, new(2, new(X: -500)), 1000);
        match.Input(1, new(99999, new(Dodge: true)), 0);
        match.Step();
        var msg = packets.Last();
        Assert.Equal(2, msg.Ack);
        Assert.Equal(new Rewind(0, 2), msg.Delays![0]);
        Assert.Equal(new Rewind(0, 12), msg.Delays[1]);
        Assert.Equal(1, msg.Frames![0][1].Skill);
        Assert.Equal(new FrameInput(X: -500), msg.Frames[1][1]);
    }

    [Fact]
    public void LocalPredictionDoesNotAdvanceAuthorityOrMutateCooldowns()
    {
        var w = Start().Begin(Data);
        w.Step([default, new(Skill: 1)]);
        w.Run(8);
        var u = w.Units[1];
        var prediction = new Prediction(w, 1);
        for (int i = 0; i < 125; i++) prediction.Predict(default);
        Assert.Equal(120, u.Skills.CounterTicks);
        Assert.Equal(0, u.Skills.Cooldown(1));
        Assert.Equal(39, w.Tick);
        Assert.Equal(120, prediction.Pending);
    }

    [Fact]
    public void RollbackReplaysOnlyNewerMovementAndDodgeOnCorrectSide()
    {
        var w = Start().Begin(Data);
        var predicted = new Prediction(w, 1);
        predicted.Predict(new(X: 1000));
        var dodge = new FrameInput(Z: -1000, Dodge: true);
        predicted.Predict(dodge);
        Assert.True(predicted.Motion.IsDodging);
        Assert.False(w.Units[1].IsDodging);
        w.Step([default, new(X: -1000)]);
        predicted.Confirm(1);
        Assert.Equal(1, predicted.Corrections);
        Assert.Equal(1, predicted.Pending);
        w.Step([default, dodge]);
        Assert.Equal(w.Units[1].Position, predicted.Motion.Position);
        Assert.Equal(w.Units[1].Stamina, predicted.Motion.Stamina);
        predicted.Confirm(2);
        Assert.Equal(0, predicted.Pending);
        Assert.Throws<InvalidDataException>(() => predicted.Confirm(4));
        Assert.Throws<InvalidDataException>(() => predicted.Confirm(1));
    }

    [Fact]
    public void RemoteInterpolationUsesFractionalTimeAndResetsForBlinks()
    {
        var remote = new RemoteMotion();
        for (int i = 0; i <= 10; i++) remote.Push(i, new(i * 100, i * 50, -100 * i));
        remote.Push(8, default);
        Assert.Equal(new Position(540, 270, -540), remote.Sample(0));
        Assert.Equal(new Position(640, 320, -640), remote.Sample(1d / 60));
        remote.Push(11, new(-9000, 100, 22), true);
        Assert.Equal(new Position(-9000, 100, 22), remote.Sample(.01));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(2, true)]
    [InlineData(12, true)]
    [InlineData(13, false)]
    public void RewindChecksNonLockingWheelAtHistoricalPosition(byte delay, bool hit)
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build(), moves: ["thunderbolt"]);
        var foe = w.Spawn(Build(), 4500);
        w.Step(new FrameInput(Skill: 0, Aim: new(4500, 0)));
        w.Run(18);
        for (int i = 0; i < 10; i++) w.Step([default, new(Z: 1000)], rewind: new(delay, 0));
        Assert.True(foe.Position.Z > 700);
        Assert.Equal(hit, foe.Hp < foe.MaxHp);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(12, true)]
    [InlineData(13, false)]
    public void CounterCanCatchOneLateHitWithinHistory(byte delay, bool expected)
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build(), moves: ["suckerpunch"]);
        w.Spawn(Build(), 4500);
        w.Step(new FrameInput(Skill: 0)); w.Run(127);
        Assert.Equal(1, w.Units[0].Skills.CounterTicks);
        w.Step([], [new(1, 0, "tackle"), new(1, 0, "tackle")], new(0, delay));
        Assert.Equal(expected ? 1 : 0, w.Events.Count(e => e.Action == "blink"));
        Assert.Equal(0, w.Units[0].Skills.CounterTicks);
    }

    [Theory]
    [InlineData(29, 2, true)]
    [InlineData(12, 12, false)]
    public void DodgeAtImpactOrHistoricalContactPreventsDamage(int dodgeAt, byte delay, bool stillDodging)
    {
        var w = new BattleWorld(Data);
        w.Spawn(Build(), moves: ["thunderbolt"]);
        var foe = w.Spawn(Build(), 4500);
        w.Step(new FrameInput(Skill: 0, Aim: new(4500, 0)));
        for (int i = 2; i <= 29; i++) w.Step([default, new(X: 1000, Dodge: i == dodgeAt)], rewind: new(delay, 0));
        Assert.Equal(stillDodging, foe.IsInvulnerable);
        Assert.Equal(foe.MaxHp, foe.Hp);
    }

    [Fact]
    public void SwitchingDropsPendingInputsFromPreviousMember()
    {
        var world = Start().Begin(Data);
        var old = world.Units[0];
        var prediction = new Prediction(world, 0);
        prediction.Predict(new(X: 1000, Dodge: true));
        world.Step(new FrameInput(SwitchTo: 1));
        world.Run(20);
        Assert.NotSame(old, world.Units[0]);
        prediction.Confirm(0);
        Assert.Equal(0, prediction.Pending);
        Assert.False(prediction.Motion.IsDodging);
        Assert.Equal(world.Units[0].Position, prediction.Motion.Position);
    }

    [Fact]
    public void SnapshotRejectsInvalidRewindAndNegativeAck()
    {
        var w = Start().Begin(Data);
        Notice packet = new("frames", Frames: [[default, default]], Events: [[]], State: MatchState.Read(w), Delays: [new(13, 0)]);
        Assert.Throws<InvalidDataException>(() => BattlePackets.ReadSnapshot(BattlePackets.Snapshot(packet)));
        Assert.Throws<InvalidDataException>(() => BattlePackets.ReadSnapshot(BattlePackets.Snapshot(packet with { Ack = -1, Delays = [default] })));
    }

    [Fact]
    public void WholeMatchSurvivesDiskRoundTripIncludingCounterPauseAndFinalFrame()
    {
        var start = Start();
        var fragile = new Showdown(Data).Import(string.Join("\n\n", Enumerable.Repeat("Shedinja\nAbility: Wonder Guard\n- Shadow Ball", 6)));
        start = start with { Setup = start.Setup with { Rules = new(Weather: Weather.Sandstorm), Teams = [start.Setup.Teams[0], fragile] } };
        var w = start.Begin(Data); var recorder = new ReplayRecorder(start, 1);
        using var stream = new MemoryStream();
        Assert.Throws<InvalidOperationException>(() => recorder.Save(stream));
        var timeline = new List<(MatchState State, SkillEvent[] Events)>();
        for (int i = 0; i < 1200 && w.Phase != BattlePhase.Finished; i++)
        {
            FrameInput[] pair = i == 0 ? [new(Skill: 1), new(Skill: 0, Aim: new(-3600, 1250))] : [default, default];
            var delay = new Rewind((byte)(i % 13), 2);
            w.Step(pair, rewind: delay); recorder.Append(w, pair, delay);
            timeline.Add((MatchState.Read(w), w.Events.ToArray()));
        }
        Assert.Contains(timeline, x => x.Events.Any(e => e.Action == "blink"));
        Assert.Contains(timeline, x => x.State.Phase == BattlePhase.FaintSwitchPause);
        recorder.Save(stream); stream.Position = 0;
        using var player = new ReplayPlayer(stream, Data);
        Assert.Equal(1, player.Side);
        foreach (var frame in timeline)
        {
            Assert.True(player.Step());
            Assert.Equal(frame.State, MatchState.Read(player.World));
            Assert.Equal(frame.Events, player.World.Events.ToArray());
        }
        Assert.False(player.Step()); Assert.Equal(0, player.World.Winner);
        var bytes = stream.ToArray();
        Assert.Throws<InvalidDataException>(() =>
        {
            using var broken = new ReplayPlayer(new MemoryStream(bytes[..^50]), Data);
            while (broken.Step()) { }
        });
    }
}
