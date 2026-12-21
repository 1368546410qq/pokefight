using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Net;

// Fixed little-endian layout. Tick is the client's monotonic input number, never the simulation clock.
public readonly record struct ClientInputPacket(int Tick, FrameInput Input);
public static class BattlePackets
{
    public const byte Version = 3;
    public const int InputSize = 20;
    public const int History = 3;
    private static byte Slot(int? i) => (byte)((i ?? -1) + 1);
    private static int? ReadSlot(byte value) => value == 0 ? null : value - 1;

    internal static void WriteInput(BinaryWriter w, FrameInput f)
    {
        w.Write((short)f.X); w.Write((short)f.Z);
        w.Write(f.Aim?.X ?? 0); w.Write(f.Aim?.Z ?? 0);
        // The three high bits contain a single action code, never a flags combination.
        int action = f.GimmickTrigger switch
        {
            Gimmick.None => 0,
            Gimmick.Mega => 1,
            Gimmick.Terastallize => 2,
            Gimmick.ZMove => 4,
            Gimmick.Dynamax => 5,
            _ => 7
        };
        w.Write((byte)((f.Sprint ? 1 : 0) | (f.Jump ? 2 : 0) | (f.Dodge ? 4 : 0) | (f.Hold ? 8 : 0) | (f.Aim.HasValue ? 16 : 0) | (action << 5)));
        w.Write((byte)(Slot(f.Skill) | Slot(f.SwitchTo) << 4));
        w.Write((byte)(Slot(f.PivotTo) | Slot(f.ItemSlot) << 4));
        w.Write((byte)f.ItemTarget);
    }
    internal static FrameInput ReadInput(BinaryReader r)
    {
        int x = r.ReadInt16(), z = r.ReadInt16(), ax = r.ReadInt32(), az = r.ReadInt32();
        byte keys = r.ReadByte(), a = r.ReadByte(), b = r.ReadByte(), target = r.ReadByte();
        if ((keys >> 5) is 3 or > 5 || (a & 15) > 4 || (a >> 4) is 1 or > 6 || (b & 15) > 6 || b >> 4 > 3 || target > 5 ||
            x is < -1000 or > 1000 || z is < -1000 or > 1000 || ax is < -100000 or > 100000 || az is < -100000 or > 100000)
            throw new InvalidDataException("Invalid input");
        return new(x, z, (keys & 1) != 0, (keys & 2) != 0, (keys & 4) != 0, ReadSlot((byte)(a & 15)),
            (keys & 16) != 0 ? new AimPoint(ax, az) : null, (keys & 8) != 0, ReadSlot((byte)(a >> 4)), ReadSlot((byte)(b & 15)), ReadSlot((byte)(b >> 4)), target, (keys >> 5) == 5 ? Gimmick.Dynamax : (Gimmick)(keys >> 5));
    }

    public static byte[] Inputs(IEnumerable<ClientInputPacket> recent)
    {
        using var bytes = new MemoryStream(); using var w = new BinaryWriter(bytes);
        w.Write(Version);
        foreach (var sample in recent) { w.Write(sample.Tick); WriteInput(w, sample.Input); }
        return bytes.ToArray();
    }
    public static ClientInputPacket[] ReadInputs(byte[] bytes)
    {
        if (bytes.Length is < 21 or > 61 || bytes[0] != Version || (bytes.Length - 1) % InputSize != 0) throw new InvalidDataException();
        using var r = new BinaryReader(new MemoryStream(bytes, 1, bytes.Length - 1));
        var result = new ClientInputPacket[(bytes.Length - 1) / InputSize];
        for (int i = 0; i < result.Length; i++) result[i] = new(r.ReadInt32(), ReadInput(r));
        return result;
    }
    internal static void WriteUnit(BinaryWriter w, UnitState u)
    {
        w.Write(u.Species); w.Write(u.X); w.Write(u.Y); w.Write(u.Z); w.Write(u.Hp); w.Write(u.Stamina);
        w.Write((byte)u.Status); w.Write((byte)u.Alive); w.Write(u.SwitchCd); w.Write(u.BagCd);
        w.Write(u.Q); w.Write(u.E); w.Write(u.R); w.Write(u.F);
    }
    private static UnitState ReadUnit(BinaryReader r) => new(r.ReadString(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(),
        (MajorStatus)r.ReadByte(), r.ReadByte(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
    internal static void WriteState(BinaryWriter w, MatchState state)
    {
        w.Write(state.Tick); w.Write((byte)state.Phase); w.Write(Slot(state.Winner)); w.Write((byte)state.Weather); w.Write((byte)state.Terrain);
        WriteUnit(w, state.Left); WriteUnit(w, state.Right);
    }
    internal static MatchState ReadState(BinaryReader r) => new(r.ReadInt64(), (BattlePhase)r.ReadByte(), ReadSlot(r.ReadByte()),
        (Weather)r.ReadByte(), (Terrain)r.ReadByte(), ReadUnit(r), ReadUnit(r));
    internal static void WriteEvents(BinaryWriter w, IReadOnlyList<SkillEvent> events)
    {
        w.Write(checked((ushort)events.Count));
        foreach (var e in events)
        {
            w.Write((byte)e.Slot); w.Write(e.MoveId); w.Write(e.Action); w.Write(e.Point.X); w.Write(e.Point.Z);
            w.Write(Slot(e.Target)); w.Write(e.Damage);
        }
    }
    public static byte[] Snapshot(Notice packet)
    {
        using var bytes = new MemoryStream(); using var w = new BinaryWriter(bytes);
        w.Write(Version); w.Write(packet.Ack); WriteState(w, packet.State!);
        WriteTransform(w, packet.State!.Left);
        WriteTransform(w, packet.State.Right);
        WritePower(w, packet.State.Left);
        WritePower(w, packet.State.Right);
        w.Write((byte)packet.Frames!.Length);
        for (int i = 0; i < packet.Frames.Length; i++)
        {
            WriteInput(w, packet.Frames[i][0]); WriteInput(w, packet.Frames[i][1]);
            w.Write(packet.Delays![i].Left); w.Write(packet.Delays[i].Right);
            WriteEvents(w, packet.Events![i]);
        }
        return bytes.ToArray();
    }
    internal static void WriteTransform(BinaryWriter w, UnitState unit)
    {
        w.Write((byte)unit.Used);
        w.Write(unit.Tera);
    }
    private static UnitState ReadTransform(BinaryReader r, UnitState unit)
    {
        byte used = r.ReadByte();
        if (used > (int)GimmickRuleSet.All) throw new InvalidDataException("Invalid transformations");
        return unit with { Used = (Gimmick)used, Tera = r.ReadString() };
    }
    internal static void WritePower(BinaryWriter w, UnitState unit)
    {
        w.Write(unit.MaxHp);
        w.Write((ushort)unit.DynamaxTicks);
        w.Write((byte)((unit.ZReady ? 1 : 0) | (unit.Gigantamax ? 2 : 0) | (unit.MaxGuard ? 4 : 0)));
    }
    private static UnitState ReadPower(BinaryReader r, UnitState unit)
    {
        int hp = r.ReadInt32(), ticks = r.ReadUInt16(), flags = r.ReadByte();
        if (ticks > BattleWorld.DynamaxDuration || flags > 7 || ticks == 0 && flags > 1 || ticks > 0 && (flags & 1) != 0)
            throw new InvalidDataException("Invalid power state");
        return unit with { MaxHp = hp, DynamaxTicks = ticks, ZReady = (flags & 1) != 0, Gigantamax = (flags & 2) != 0, MaxGuard = (flags & 4) != 0 };
    }
    public static Notice ReadSnapshot(byte[] bytes)
    {
        using var r = new BinaryReader(new MemoryStream(bytes));
        if (r.ReadByte() != Version) throw new InvalidDataException("Protocol mismatch");
        int ack = r.ReadInt32(); var state = ReadState(r);
        state = state with { Left = ReadTransform(r, state.Left), Right = ReadTransform(r, state.Right) };
        state = state with { Left = ReadPower(r, state.Left), Right = ReadPower(r, state.Right) };
        int count = r.ReadByte();
        if (ack < 0 || count is < 1 or > 2) throw new InvalidDataException();
        var frames = new FrameInput[count][]; var events = new SkillEvent[count][]; var delays = new Rewind[count];
        for (int i = 0; i < count; i++)
        {
            frames[i] = [ReadInput(r), ReadInput(r)]; delays[i] = new(r.ReadByte(), r.ReadByte());
            if (delays[i].Left > Rewind.Limit || delays[i].Right > Rewind.Limit) throw new InvalidDataException("Invalid rewind");
            int length = r.ReadUInt16(); if (length > 1024) throw new InvalidDataException();
            events[i] = new SkillEvent[length];
            for (int j = 0; j < length; j++) events[i][j] = new(r.ReadByte(), r.ReadString(), r.ReadString(), new(r.ReadInt32(), r.ReadInt32()), ReadSlot(r.ReadByte()), r.ReadInt32());
        }
        if (r.BaseStream.Position != bytes.Length) throw new InvalidDataException();
        return new("frames", Frames: frames, Events: events, State: state, Ack: ack, Delays: delays);
    }
}
