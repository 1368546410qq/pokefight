using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using PokeFight.Core.Combat;
using PokeFight.Core.Data;
using PokeFight.Core.Net;
using static PokeFight.Core.Net.BattlePackets;

namespace PokeFight.Core.Replay;

// PFR1 stores the initial setup, authoritative trainer inputs and measured rewind for every simulation step.
// A short per-tick digest detects incompatible data or divergent playback including intermediate events.
public sealed class ReplayRecorder(MatchStart start, int side)
{
    private readonly MemoryStream _frames = new();
    private int _count;
    private bool _finished;
    internal const int Magic = 0x31524650;
    internal static ulong Fingerprint(BattleWorld world)
    {
        using var buffer = new MemoryStream(512);
        using var writer = new BinaryWriter(buffer);
        var state = MatchState.Read(world);
        WriteState(writer, state);
        if (world.Doubles) WritePartners(writer, state);
        // Leave the digest of pre-transformation PFR1 recordings unchanged.
        if (world.Doubles || (state.Left.Used | state.Right.Used) != Gimmick.None)
        {
            WriteTransform(writer, state.Left);
            WriteTransform(writer, state.Right);
            foreach (var member in world.Teams.SelectMany(t => t.Members))
            {
                writer.Write(member.Build.TeraType ?? "");
                writer.Write(member.Build.Ability);
                writer.Write(member.IsMega);
            }
        }
        if (world.Doubles || state.Left.ZReady || state.Right.ZReady || ((state.Left.Used | state.Right.Used) & (Gimmick.ZMove | Gimmick.Dynamax)) != 0)
        {
            writer.Write(world.GravityTicks);
            WritePower(writer, state.Left);
            WritePower(writer, state.Right);
            foreach (var u in world.Units)
            {
                foreach (var move in u.Skills.Moves) { writer.Write(move.Id); writer.Write(move.ZPowered); }
                writer.Write(u.Conditions.Trapped); writer.Write(u.Conditions.Infatuated);
                writer.Write(u.Conditions.Torment); writer.Write(u.Conditions.Drowsy);
                var stages = u.Build.Stages;
                writer.Write(stages.Atk); writer.Write(stages.Def); writer.Write(stages.Spa); writer.Write(stages.Spd);
                writer.Write(stages.Spe); writer.Write(stages.Accuracy); writer.Write(stages.Evasion);
            }
        }
        WriteEvents(writer, world.Events);
        writer.Write(world.ActiveTicks); writer.Write(world.PauseTicks);
        writer.Write(world.TerrainTicks); writer.Write(world.WeatherTicks); writer.Write(world.TrickRoomTicks);
        foreach (var team in world.Teams)
        {
            writer.Write((byte)team.Phase); writer.Write(team.Remaining); writer.Write(team.Selected);
            writer.Write(team.Bag.Remaining); writer.Write(team.Bag.ActiveSlot);
            foreach (var slot in team.Bag.Slots) writer.Write((byte)slot);
            foreach (var u in team.Members)
            {
                writer.Write(u.Build.Species.Id); writer.Write(u.Hp); writer.Write(u.Build.Item); writer.Write((byte)u.Build.Status);
                writer.Write(u.Skills.CounterTicks); writer.Write(u.Skills.ShieldTicks); writer.Write(u.InvulnerabilityRemaining);
                for (int i = 0; i < u.Skills.Moves.Count; i++) writer.Write(u.Skills.Cooldown(i));
            }
        }
        Span<byte> digest = stackalloc byte[32];
        SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), digest);
        return BinaryPrimitives.ReadUInt64LittleEndian(digest);
    }
    public void Append(BattleWorld world, FrameInput[] pair, Rewind rewind)
    {
        if (_finished || world.Tick != start.Elapsed + _count + 1 || pair.Length != world.Players) throw new InvalidOperationException("Non-contiguous replay");
        using var w = new BinaryWriter(_frames, System.Text.Encoding.UTF8, true);
        WriteFrame(w, pair, rewind);
        w.Write(Fingerprint(world));
        _count++; _finished = world.Phase == BattlePhase.Finished;
    }
    public void Save(Stream destination)
    {
        if (!_finished) throw new InvalidOperationException("No final result");
        using var compressed = new BrotliStream(destination, CompressionLevel.Fastest, true);
        using var w = new BinaryWriter(compressed);
        var header = JsonSerializer.SerializeToUtf8Bytes(start, MatchProtocol.Json);
        w.Write(Magic); w.Write(side); w.Write(header.Length); w.Write(header); w.Write(_count);
        _frames.WriteTo(compressed);
        w.Write(Magic);
    }
}

public sealed class ReplayPlayer : IDisposable
{
    private readonly BinaryReader _reader;
    public int Side { get; }
    public MatchStart Start { get; }
    public BattleWorld World { get; }
    public int Total { get; }
    public int Played { get; private set; }
    public ReplayPlayer(Stream source, DataRegistry data)
    {
        _reader = new BinaryReader(new BrotliStream(source, CompressionMode.Decompress));
        try
        {
            if (_reader.ReadInt32() != ReplayRecorder.Magic) throw new InvalidDataException("录像版本不兼容");
            Side = _reader.ReadInt32(); int length = _reader.ReadInt32();
            if (Side is < 0 or > 3 || length is <= 0 or > 131072) throw new InvalidDataException();
            Start = JsonSerializer.Deserialize<MatchStart>(_reader.ReadBytes(length), MatchProtocol.Json) ?? throw new InvalidDataException();
            Total = _reader.ReadInt32();
            if (Total <= 0 || Start.Setup is not { Rules: { } rules, Teams: not null, Bags: not null } || Start.Picks == null || Side >= rules.Players || Start.Picks.Length != rules.Players || Start.Setup.Teams.Length != rules.Players || Start.Setup.Bags.Length != rules.Players || Start.Elapsed is < 0 or > BattleWorld.PreviewTicks || !Start.Setup.Rules.Valid() ||
                Start.Picks.Any(p => p == null || p.Length != rules.Picks || p.Any(i => (uint)i >= (rules.FourPlayers ? 3 : 6)) || p.Distinct().Count() != p.Length) ||
                Start.Setup.Bags.Any(b => b == null || b.Length > 3 || b.Any(i => !Enum.IsDefined(i))))
                throw new InvalidDataException("录像阵容无效");
            var codec = new Teams.Showdown(data);
            foreach (var team in Start.Setup.Teams)
            {
                if (team is not { Length: 6 } || team.Any(x => x is not { Moves.Length: >= 1 and <= 4, Ivs: not null, Evs: not null } || x.Moves.Any(m => m == null))) throw new InvalidDataException();
                codec.Import(codec.Export(team));
            }
            World = Start.Begin(data);
        }
        catch (Exception e) when (e is JsonException or ArgumentException or FormatException or KeyNotFoundException or EndOfStreamException or InvalidOperationException)
        {
            Dispose(); throw new InvalidDataException("录像头损坏或数据版本不兼容", e);
        }
        catch { Dispose(); throw; }
    }
    public bool Step()
    {
        if (Played == Total) return false;
        try { return ReadFrame(); }
        catch (Exception e) when (e is EndOfStreamException or InvalidOperationException)
        { throw new InvalidDataException($"第 {Played + 1} 帧录像数据不完整", e); }
    }
    private bool ReadFrame()
    {
        var (pair, rewind) = ReadFrameData(_reader, World.Players);
        World.Step(pair, rewind: rewind); Played++;
        if (ReplayRecorder.Fingerprint(World) != _reader.ReadUInt64() || (Played == Total) != (World.Phase == BattlePhase.Finished))
            throw new InvalidDataException($"第 {Played} 帧不同步，请检查录像及数据版本");
        if (Played == Total && (_reader.ReadInt32() != ReplayRecorder.Magic || _reader.BaseStream.ReadByte() != -1))
            throw new InvalidDataException("录像尾部损坏");
        return true;
    }
    public void Dispose() => _reader.Dispose();
}
