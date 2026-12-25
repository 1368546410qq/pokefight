using System;
using System.Text.Json;
using System.Linq;
using Godot;
using PokeFight.Core.Combat;
using PokeFight.Core.Net;

namespace PokeFight.Client;

public partial class Main
{
    internal int LocalSide { get; private set; }
    internal bool Online { get; private set; }
    private bool _offlineBag;
    private WebSocketPeer? _socket;
    private Command? _pendingJoin;
    private ulong _since;
    private ulong _udpWaitStart;
    private bool _waiting;
    private bool _useWsTransport;
    internal bool UsingWsFallback => _useWsTransport;
    private BattleLink? _link;
    private Prediction? _prediction;
    private readonly RemoteMotion[] _remote = [new(), new(), new(), new()];
    private MatchState? _result;
    private readonly Vector3[] _display = new Vector3[4];
    private Vector3 _offset;
    private int _testPort;
    internal Vector3 DisplayPoint(int side) => _prediction == null ? Point(World.Units[side]) : _display[side];
    internal PokemonEntity LocalMotion => _prediction?.Motion ?? World.Units[LocalSide];
    internal int Rtt => _link?.Rtt ?? 0;
    private void UpdateMotion(double delta)
    {
        if (_prediction == null) return;
        _offset = _offset.Lerp(Vector3.Zero, 1 - Mathf.Exp(-18 * (float)delta));
        // A burst of physics ticks after a delayed render must not turn a dodge into a teleport.
        // Allow the full 300 mm/tick dash plus catch-up, capped at two dash steps per render.
        float advance = Mathf.Clamp((float)delta * 24f, .3f, .6f);
        _display[LocalSide] = _display[LocalSide].MoveToward(Point(_prediction.Motion) + _offset, advance);
        for (int i = 0; i < World.Units.Count; i++) if (i != LocalSide)
        {
            var p = _remote[i].Sample(delta);
            _display[i] = _display[i].MoveToward(new Vector3(p.X, p.Y, p.Z) * .001f, advance);
        }
        MeasureMotion();
    }
    private void Reconcile(Notice n)
    {
        bool Jumped(int side) => n.Events!.Any(events => events.Any(e => e.Slot == side && e.Action is "blink" or "switch" or "land" or "dash" or "lunge"));
        var before = Point(_prediction!.Motion);
        _prediction.Confirm(n.Ack);
        for (int side = 0; side < World.Units.Count; side++)
            if (Jumped(side)) _display[side] = Point(World.Units[side]);
        _offset = Jumped(LocalSide) ? Vector3.Zero : (_offset + before - Point(_prediction.Motion)).LimitLength(1.5f);
    }

    internal Core.Profiles.TrainerSummary[]? OnlineTrainers { get; private set; }
    internal int? LastRatingDelta { get; private set; }
    internal int? LastNewRating { get; private set; }
    internal string? LastRankTier { get; private set; }
    internal Core.Profiles.FriendshipGain[]? LastFriendshipGains { get; private set; }
    private bool _offlineRecorded;

    internal static string NormalizeServerAddress(string raw)
    {
        string s = (raw ?? "").Trim();
        if (s.Length == 0) return "ws://127.0.0.1:5000/ws";
        if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) s = "ws://" + s[7..];
        else if (s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) s = "wss://" + s[8..];
        else if (!s.Contains("://", StringComparison.Ordinal)) s = "ws://" + s;
        if (Uri.TryCreate(s, UriKind.Absolute, out var u))
        {
            if (string.IsNullOrEmpty(u.AbsolutePath) || u.AbsolutePath == "/")
                s = $"{u.Scheme}://{u.Authority}/ws";
        }
        return s;
    }

    private void ConnectRoom(string kind)
    {
        _address = NormalizeServerAddress(_address);
        if (!Uri.TryCreate(_address, UriKind.Absolute, out var uri) || uri.Scheme is not ("ws" or "wss"))
        { Lobby("请输入 ws:// 或 wss:// 服务器地址"); return; }
        if (kind == "join" && _code.Length != 6) { Lobby("请输入六位房间码"); return; }
        if (kind == "ranked")
        {
            bool doubles = _rules.Count == 4 || _rules.FourPlayers;
            var eval = Core.Teams.TierPoints.EvaluateTeam(_data, _roster, doubles);
            if (!eval.IsLegal) { Lobby($"排位队伍总分 {eval.TotalPoints} 超出上限 {eval.Budget}，请先调整队伍"); return; }
        }
        _socket = new WebSocketPeer { InboundBufferSize = 512 * 1024, OutboundBufferSize = 128 * 1024, MaxQueuedPackets = 180 };
        if (_socket.ConnectToUrl(_address) != Error.Ok) { LeaveOnline("无法连接服务器"); return; }
        _waiting = false;
        _useWsTransport = false;
        _udpWaitStart = 0;
        _since = Time.GetTicksMsec();
        LastRatingDelta = null; LastNewRating = null; LastRankTier = null; LastFriendshipGains = null; OnlineTrainers = null;
        var rules = kind == "ranked" ? new RoomRules(_rules.Count == 4 ? 4 : 3, Items: false, FourPlayers: _rules.FourPlayers, Ranked: true, AllowAffection: false) : _rules;
        _pendingJoin = new(kind, _codec.Export(_roster), _onlineBag, rules, _code, Token: _profile.Token);
        Page("正在连接", _address, "取消", () => LeaveOnline());
    }
    private void Send(Command command)
    {
        if (_socket?.SendText(JsonSerializer.Serialize(command, MatchProtocol.Json)) != Error.Ok) LeaveOnline("发送失败，请检查连接");
    }
    private void DisconnectRoom()
    {
        if (_socket != null)
        {
            if (_socket.GetReadyState() == WebSocketPeer.State.Open) { _socket.Close(); _socket.Poll(); }
            _socket.Dispose(); _socket = null;
        }
        _link?.Dispose(); _link = null; _prediction = null; _result = null;
        _pendingJoin = null; _useWsTransport = false; _udpWaitStart = 0;
    }
    public override void _ExitTree()
    {
        DisconnectRoom();
        _playback?.Dispose();
        try { if (_localServerProc is { HasExited: false }) _localServerProc.Kill(); } catch (Exception) { }
    }
    private void LeaveOnline(string reason = "")
    {
        DisconnectRoom(); _selecting = false; _recording = null;
        if (Online)
        {
            LocalSide = 0; Online = false; BagEnabled = _offlineBag;
            _cry.Stop(); ResetBattle();
        }
        if (_testRole != null)
        {
            // The other client may exit during the short grace period after both checks passed.
            if (_passed) GetTree().Quit();
            else FailCheck(reason);
            return;
        }
        Lobby(reason);
    }
    private void NetworkTick()
    {
        if (_testRole != null) OnlineCheck();
        if (_socket == null) return;
        try { PollRoom(); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or System.Collections.Generic.KeyNotFoundException
            or System.IO.InvalidDataException or System.IO.IOException or System.Net.Sockets.SocketException)
        { LeaveOnline("连接或数据异常，" + e.Message); }
    }
    private void PollRoom()
    {
        _socket!.Poll();
        if (_socket.GetReadyState() == WebSocketPeer.State.Closed)
        {
            bool isLocal = _address.Contains("127.0.0.1", StringComparison.Ordinal) || _address.Contains("localhost", StringComparison.OrdinalIgnoreCase);
            LeaveOnline(isLocal && !Online && !_waiting
                ? "无法连接本机服务器，请先点击大厅上方的「启动本机服」或运行 start-server.ps1"
                : "连接已断开，请检查服务器地址、端口与网络");
            return;
        }
        if (!_waiting && Time.GetTicksMsec() - _since > 10000)
        { LeaveOnline("服务器响应超时"); return; }
        if (_socket.GetReadyState() != WebSocketPeer.State.Open) return;
        _link?.Poll();
        if (_link?.Lost == true)
        {
            if (!Online)
            {
                // UDP handshake failed before match started; fall back smoothly to WebSocket!
                _link.Dispose(); _link = null; _useWsTransport = true;
            }
            else { LeaveOnline("UDP 连接已断开，请检查服务端 UDP 端口"); return; }
        }
        if (_pendingJoin != null && (_link?.Connected == true || _useWsTransport || (_udpWaitStart > 0 && Time.GetTicksMsec() - _udpWaitStart > 1500)))
        {
            if (!_useWsTransport && _link?.Connected != true)
            {
                _link?.Dispose(); _link = null; _useWsTransport = true;
                GD.Print("Online · UDP unreachable, falling back to WebSocket transport");
            }
            var cmd = _pendingJoin; _pendingJoin = null; Send(cmd);
        }
        while (_socket != null && _socket.GetAvailablePacketCount() > 0)
        {
            _since = Time.GetTicksMsec();
            var msg = JsonSerializer.Deserialize<Notice>(_socket.GetPacket(), MatchProtocol.Json);
            if (msg == null) { LeaveOnline("空消息"); return; }
            Receive(msg);
        }
        while (Online && _link != null && _link.Packets.TryDequeue(out var packet))
        {
            _since = Time.GetTicksMsec();
            if (packet.State!.Tick != World.Tick + packet.Frames!.Length) { LeaveOnline("UDP 快照帧序错误"); return; }
            Receive(packet);
        }
        if (Online && !Finished)
        {
            var pkt = _prediction!.Predict(ReadPlayer());
            if (!_useWsTransport && _link?.Connected == true) _link.Send(pkt);
            else Send(new("input", Input: pkt.Input, InputTick: pkt.Tick));
        }
        if (Online && Finished && _result != null)
        {
            if (_result != MatchState.Read(World)) { LeaveOnline("结算状态不一致"); return; }
            SaveReplay();
            DisconnectRoom();
        }
    }
    private void Receive(Notice n)
    {
        switch (n.Kind)
        {
            case "error": case "left": LeaveOnline(n.Message ?? "已退出房间"); return;
            case "udp":
                _udpWaitStart = Time.GetTicksMsec();
                try
                {
                    _link = new BattleLink(new Uri(_address).DnsSafeHost, _testPort == 0 ? n.Port : _testPort, n.Ticket!);
                }
                catch (Exception e)
                {
                    GD.PushWarning($"UDP init failed, falling back to WS: {e.Message}");
                    _link = null;
                    _useWsTransport = true;
                }
                return;
            case "result": _result = n.State; return;
            case "profile_update":
                LastRatingDelta = n.RatingDelta;
                LastNewRating = n.NewRating;
                LastRankTier = n.RankTier;
                LastFriendshipGains = n.FriendshipGains;
                _profile.ApplyOnlineUpdate(n.NewRating, n.RankTier, n.FriendshipGains);
                return;
            case "waiting": _waiting = true; Waiting(n); break;
            case "preview": _waiting = false; OnlineTrainers = n.Trainers; TeamSelect(n); break;
            case "clock": Clock(n); break;
            case "start":
                var start = n.Start!;
                _selecting = false; ClosePage();
                _offlineBag = BagEnabled;
                Online = true; _recording = new(start, n.Side); _lastReplay = null;
                BindMatch(start.Begin(_data), start, n.Side);
                _prediction = new Prediction(World, LocalSide); _offset = Vector3.Zero;
                for (int side = 0; side < World.Units.Count; side++)
                {
                    _remote[side] = new(); _remote[side].Push(World.Tick, World.Units[side].Position);
                    _display[side] = Point(World.Units[side]);
                }
                GD.Print($"Online · side={LocalSide} size={World.TeamSize} items={BagEnabled} night={Field.Night} map={Field.Map} time={Field.Time} sky={World.Weather} field={World.Terrain} cry={_cry.Stream != null}");
                break;
            case "frames":
                for (int i = 0; i < n.Frames!.Length; i++)
                {
                    var before = Point(World.Units[LocalSide]);
                    World.Step(n.Frames[i], rewind: n.Delays![i]);
                    FollowControl();
                    for (int side = 0; side < World.Units.Count; side++) _remote[side].Push(World.Tick, World.Units[side].Position, World.Events.Any(e => e.Slot == side && e.Action is "blink" or "switch" or "land" or "dash" or "lunge"));
                    if (!World.Events.SequenceEqual(n.Events![i])) { LeaveOnline($"第 {World.Tick} 帧事件与服务器不一致"); return; }
                    _recording!.Append(World, n.Frames[i], n.Delays[i]);
                    RenderStep(BattleWorld.DeltaSeconds, before);
                }
                Reconcile(n);
                break;
        }
        if (n.State != null && MatchState.Read(World) != n.State) { LeaveOnline($"第 {n.State.Tick} 帧与服务器不一致，请检查数据版本"); return; }
        if (_testRole != null) ObserveCheck(n);
    }
}
