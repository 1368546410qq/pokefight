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
    private sealed class Room(string code, RoomRules rules, Entry host, bool quick)
    {
        public string Code => code;
        public RoomRules Rules => rules;
        public bool Quick => quick;
        public Entry Host => host;
        public Entry? Guest;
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
                room.Game.Receive(room.Host.Player == player ? 0 : 1, cmd);
        }
    }

    private void Join(Entry entrant, Command cmd)
    {
        var player = entrant.Player;
        if (_joined.ContainsKey(player)) { player.Send(new("error", "你已在房间内")); return; }
        Room? room = null;
        if (cmd.Kind == "join")
        {
            if (cmd.Code == null || !_rooms.TryGetValue(cmd.Code, out room) || room.Quick || room.Guest != null)
            { player.Send(new("error", "房间不存在或已满")); return; }
        }
        else
        {
            if (cmd.Rules == null || !cmd.Rules.Valid()) { player.Send(new("error", "房间规则不合法")); return; }
            bool quick = cmd.Kind == "quick";
            var rules = quick ? new RoomRules(cmd.Rules.Count) : cmd.Rules;
            if (quick) room = _rooms.Values.FirstOrDefault(r => r.Quick && r.Guest == null && r.Rules == rules);
            if (room == null)
            {
                string code;
                do { code = Random.Shared.Next(100000, 1000000).ToString(); } while (_rooms.ContainsKey(code));
                room = new(code, rules, entrant, quick);
                _rooms.Add(code, room);
                _joined.Add(player, room);
                player.Send(new("waiting", Code: quick ? null : code, Rules: rules));
                return;
            }
        }
        room.Guest = entrant;
        _joined.Add(player, room);
        var setup = new MatchSetup(room.Rules, (uint)Random.Shared.Next(1, int.MaxValue),
            [room.Host.Team, entrant.Team], [room.Host.Bag, entrant.Bag]);
        room.Game = new(data, setup, (side, notice) => (side == 0 ? room.Host.Player : player).Send(notice));
        room.Game.Preview();
    }

    public void Input(Player player, ClientInputPacket[] samples, int rtt)
    {
        lock (_gate)
        {
            if (!_joined.TryGetValue(player, out var room) || room.Game == null) return;
            foreach (var sample in samples) room.Game.Input(room.Host.Player == player ? 0 : 1, sample, rtt);
        }
    }

    public void Leave(Player player)
    {
        lock (_gate)
        {
            if (!_joined.TryGetValue(player, out var room)) return;
            if (room.Guest != null)
                (room.Host.Player == player ? room.Guest.Player : room.Host.Player).Send(new("left", "对方已离开，房间已关闭"));
            Remove(room);
        }
    }

    private void Remove(Room room)
    {
        _rooms.Remove(room.Code);
        _joined.Remove(room.Host.Player);
        if (room.Guest != null) _joined.Remove(room.Guest.Player);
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
                            room.Host.Player.Send(new("left", "对局异常终止"));
                            room.Guest!.Player.Send(new("left", "对局异常终止"));
                            Remove(room);
                        }
                    }
                }
            }
            await Task.Delay(TimeSpan.FromSeconds(Math.Max(.001, (tick + 1) * BattleWorld.DeltaSeconds - clock.Elapsed.TotalSeconds)), stoppingToken);
        }
    }
}
