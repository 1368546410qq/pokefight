using System.Collections.Concurrent;
using System.Net;
using LiteNetLib;
using PokeFight.Core.Net;
using PokeFight.Server.Lobby;

namespace PokeFight.Server.Transport;

public sealed class BattleTransport : BackgroundService
{
    private readonly NetManager _net;
    private readonly ConcurrentDictionary<string, Player> _tickets = new();
    private readonly ConcurrentDictionary<Player, NetPeer> _links = new();
    public int Port => _net.LocalPort;
    public int PublicPort { get; }
    public static bool IsLocalHost(string? host) =>
        string.IsNullOrWhiteSpace(host) ||
        host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
        host.Equals("::1", StringComparison.OrdinalIgnoreCase) ||
        host.Equals("[::1]", StringComparison.OrdinalIgnoreCase);
    public int AdvertisedPort(string? requestHost) => PublicPort > 0 && !IsLocalHost(requestHost) ? PublicPort : Port;
    public BattleTransport(MatchLobby lobby, IConfiguration config, ILogger<BattleTransport> logger)
    {
        PublicPort = config.GetValue("PublicUdpPort", 0);
        var events = new EventBasedNetListener();
        _net = new(events) { AutoRecycle = true, UpdateTime = 4, PingInterval = 250, IPv6Enabled = false };
        events.ConnectionRequestEvent += request =>
        {
            if (request.Data.AvailableBytes != 34 || !request.Data.TryGetString(out var key) || !_tickets.TryRemove(key, out var player))
            { request.Reject(); return; }
            var peer = request.Accept();
            if (peer == null) return;
            peer.Tag = player;
            _links[player] = peer;
        };
        events.PeerDisconnectedEvent += (peer, reason) =>
        {
            if (peer.Tag is Player player && _links.TryRemove(player, out _))
            {
                lobby.Leave(player);
                player.Send(new("left", "战斗连接已断开"));
            }
        };
        events.NetworkReceiveEvent += (peer, reader, channel, method) =>
        {
            if (method != DeliveryMethod.Sequenced || channel != 0 || peer.Tag is not Player player || reader.AvailableBytes > 61) return;
            try { lobby.Input(player, BattlePackets.ReadInputs(reader.GetRemainingBytes()), peer.RoundTripTime); }
            catch (InvalidDataException) { peer.Disconnect(); }
        };
        var address = IPAddress.Parse(config["UdpAddress"] ?? "0.0.0.0");
        if (!_net.Start(address, IPAddress.IPv6Any, config.GetValue("UdpPort", 5001))) throw new IOException("UDP bind failed");
        logger.LogInformation("Battle UDP {Address}:{Port} (public={PublicPort})", address, Port, PublicPort > 0 ? PublicPort : Port);
    }
    public string Register(Player player)
    {
        string key = Guid.NewGuid().ToString("N");
        _tickets[key] = player;
        return key;
    }
    public bool Connected(Player player) => _links.ContainsKey(player);
    public void Send(Player player, Notice packet)
    {
        if (_links.TryGetValue(player, out var peer)) peer.Send(BattlePackets.Snapshot(packet), DeliveryMethod.ReliableOrdered);
    }
    public void Remove(Player player, string ticket)
    {
        _tickets.TryRemove(ticket, out _);
        if (_links.TryRemove(player, out var peer)) peer.Disconnect();
    }
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                _net.PollEvents();
                await Task.Delay(2, stoppingToken);
            }
        }
        finally { _net.Stop(); }
    }
}
