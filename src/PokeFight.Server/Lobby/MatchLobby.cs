using System.Diagnostics;
using PokeFight.Core.Combat;
using PokeFight.Core.Data;
using PokeFight.Core.Net;
using PokeFight.Core.Teams;
using PokeFight.Server.Simulation;

namespace PokeFight.Server.Lobby;

public sealed class Player(Action<Notice> publish)
{
    internal void Send(Notice notice) => publish(notice);
}

public sealed class MatchLobby(DataRegistry data, ILogger<MatchLobby> logger) : BackgroundService
{
    private sealed record Entry(Player Player, TeamSet[] Team, TrainerItem[] Bag);
    private sealed class Room(string code, RoomRules rules, bool quick)
    {
        public string Code => code;
        public RoomRules Rules => rules;
        public bool Quick => quick;
        public List<Entry> Entries { get; } = [];
        public bool Full => Entries.Count == Rules.Players;
        // Consecutive joiners team up. The simulation alternates sides by slot.
        public int Slot(Player player) => Entries.FindIndex(e => e.Player == player) switch { 1 when Rules.FourPlayers => 2, 2 => 1, var index => index };
        public Match? Game;
    }

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Room> _rooms = [];
    private readonly Dictionary<Player, Room> _joined = [];
    private readonly Showdown _teams = new(data);

    public void Receive(Player player, Command cmd)
    {
        if (cmd.Kind is "create" or "join" or "quick")
        {
            if (cmd.Team == null || cmd.Bag is not { Length: <= 3 } || cmd.Bag.Any(i => !Enum.IsDefined(i)))
            { player.Send(new("error", "队伍或背包无效")); return; }
            try
            {
                var entry = new Entry(player, _teams.Import(cmd.Team), cmd.Bag);
                lock (_gate) Join(entry, cmd);
            }
            catch (FormatException e) { player.Send(new("error", e.Message)); }
            return;
        }
        lock (_gate)
        {
            if (_joined.TryGetValue(player, out var room) && room.Game != null)
                room.Game.Receive(room.Slot(player), cmd);
        }
    }

    private void Join(Entry entrant, Command cmd)
    {
        var player = entrant.Player;
        if (_joined.ContainsKey(player)) { player.Send(new("error", "你已在房间内")); return; }
        Room? room = null;
        if (cmd.Kind == "join")
        {
            if (cmd.Code == null || !_rooms.TryGetValue(cmd.Code, out room) || room.Quick || room.Full)
            { player.Send(new("error", "房间不存在或已满")); return; }
        }
        else
        {
            if (cmd.Rules == null || !cmd.Rules.Valid()) { player.Send(new("error", "房间规则不合法")); return; }
            bool quick = cmd.Kind == "quick";
            var rules = quick ? new RoomRules(cmd.Rules.Count, FourPlayers: cmd.Rules.FourPlayers) : cmd.Rules;
            if (quick) room = _rooms.Values.FirstOrDefault(r => r.Quick && !r.Full && r.Rules == rules);
            if (room == null)
            {
                string code;
                do { code = Random.Shared.Next(100000, 1000000).ToString(); } while (_rooms.ContainsKey(code));
                room = new(code, rules, quick);
                _rooms.Add(code, room);

            }
        }
        room.Entries.Add(entrant);
        _joined.Add(player, room);
        if (!room.Full)
        {
            foreach (var e in room.Entries) e.Player.Send(new("waiting", Code: room.Quick ? null : room.Code, Rules: room.Rules, Side: room.Slot(e.Player), Remaining: room.Rules.Players - room.Entries.Count));
            return;
        }
        var seats = room.Entries.OrderBy(e => room.Slot(e.Player)).ToArray();
        var setup = new MatchSetup(room.Rules, (uint)Random.Shared.Next(1, int.MaxValue),
            seats.Select(e => e.Team).ToArray(), seats.Select(e => e.Bag).ToArray());
        room.Game = new(data, setup, (side, notice) => seats[side].Player.Send(notice));
        room.Game.Preview();
    }

    public void Input(Player player, ClientInputPacket[] samples, int rtt)
    {
        lock (_gate)
        {
            if (!_joined.TryGetValue(player, out var room) || room.Game == null) return;
            foreach (var sample in samples) room.Game.Input(room.Slot(player), sample, rtt);
        }
    }

    public void Leave(Player player)
    {
        lock (_gate)
        {
            if (!_joined.TryGetValue(player, out var room)) return;
            foreach (var e in room.Entries) if (e.Player != player) e.Player.Send(new("left", "有玩家离开，房间已关闭"));
            Remove(room);
        }
    }

    private void Remove(Room room)
    {
        _rooms.Remove(room.Code);
        foreach (var e in room.Entries) _joined.Remove(e.Player);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var clock = Stopwatch.StartNew();
        long tick = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            long target = (long)(clock.Elapsed.TotalSeconds * BattleWorld.TickRate);
            while (tick < target)
            {
                tick++;
                lock (_gate)
                {
                    foreach (var room in _rooms.Values)
                    {
                        if (room.Game == null) continue;
                        try
                        {
                            room.Game.Step();
                            if (room.Game.Finished) Remove(room);
                        }
                        catch (Exception e)
                        {
                            logger.LogError(e, "Simulation failed in room {Code}", room.Code);
                            foreach (var entry in room.Entries) entry.Player.Send(new("left", "对局异常终止"));
                            Remove(room);
                        }
                    }
                }
            }
            await Task.Delay(TimeSpan.FromSeconds(Math.Max(.001, (tick + 1) * BattleWorld.DeltaSeconds - clock.Elapsed.TotalSeconds)), stoppingToken);
        }
    }
}
