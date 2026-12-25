using System;
using System.Collections.Generic;
using System.IO;
using LiteNetLib;
using PokeFight.Core.Net;

namespace PokeFight.Client;

internal sealed class BattleLink : IDisposable
{
    private readonly NetManager _net;
    private readonly Queue<ClientInputPacket> _recent = new();
    private NetPeer? _peer;
    internal bool Lost { get; private set; }
    internal bool Connected => _peer != null;
    internal int Rtt => _peer?.RoundTripTime ?? 0;
    internal readonly Queue<Notice> Packets = new();
    public BattleLink(string host, int port, string ticket)
    {
        var events = new EventBasedNetListener();
        _net = new(events) { AutoRecycle = true, UpdateTime = 4, PingInterval = 250, IPv6Enabled = false };
        events.PeerConnectedEvent += peer => _peer = peer;
        events.PeerDisconnectedEvent += (_, _) => Lost = true;
        events.NetworkReceiveEvent += (_, reader, _, method) =>
        {
            if (method != DeliveryMethod.ReliableOrdered || reader.AvailableBytes > 65536 || Packets.Count >= 180) { Lost = true; return; }
            try { Packets.Enqueue(BattlePackets.ReadSnapshot(reader.GetRemainingBytes())); }
            catch (Exception e) when (e is IOException or InvalidDataException or FormatException) { Lost = true; }
        };
        try
        {
            string target = string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ? "127.0.0.1" : host;
            if (!_net.Start() || _net.Connect(target, port, ticket) == null) throw new InvalidOperationException("UDP connection failed");
        }
        catch { _net.Stop(); throw; }
    }
    public void Send(ClientInputPacket packet)
    {
        _recent.Enqueue(packet);
        if (_recent.Count > BattlePackets.History) _recent.Dequeue();
        _peer!.Send(BattlePackets.Inputs(_recent), DeliveryMethod.Sequenced);
    }
    public void Poll() => _net.PollEvents();
    public void Dispose() => _net.Stop();
}
