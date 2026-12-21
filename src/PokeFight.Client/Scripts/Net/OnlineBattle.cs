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
    private bool _offlineBag, _offlineNight;
    private WebSocketPeer? _socket;
    private Command? _pendingJoin;
    private ulong _since;
    private bool _waiting;

    private void ConnectRoom(string kind)
    {
        if (!Uri.TryCreate(_address, UriKind.Absolute, out var uri) || uri.Scheme is not ("ws" or "wss"))
        { Lobby("请输入 ws:// 或 wss:// 服务器地址"); return; }
        if (kind == "join" && _code.Length != 6) { Lobby("请输入六位房间码"); return; }
        _socket = new WebSocketPeer { InboundBufferSize = 512 * 1024, OutboundBufferSize = 128 * 1024, MaxQueuedPackets = 180 };
        if (_socket.ConnectToUrl(_address) != Error.Ok) { LeaveOnline("无法连接服务器"); return; }
        _waiting = false;
        _since = Time.GetTicksMsec();
        _pendingJoin = new(kind, _codec.Export(_roster), _onlineBag, _rules, _code);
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
        _pendingJoin = null;
    }
    public override void _ExitTree() => DisconnectRoom();
    private void LeaveOnline(string reason = "")
    {
        DisconnectRoom(); _selecting = false;
        if (Online)
        {
            LocalSide = 0; Online = false; BagEnabled = _offlineBag; Field.Night = _offlineNight;
            _cry.Stop(); ResetBattle();
        }
        if (_testRole != null) { FailCheck(reason); return; }
        Lobby(reason);
    }
    private void NetworkTick()
    {
        if (_testRole != null) OnlineCheck();
        if (_socket == null) return;
        _socket.Poll();
        if (_socket.GetReadyState() == WebSocketPeer.State.Closed) { LeaveOnline("已断开，请检查服务器地址与网络"); return; }
        if (!_waiting && Time.GetTicksMsec() - _since > 10000)
        { LeaveOnline("服务器响应超时"); return; }
        if (_socket.GetReadyState() != WebSocketPeer.State.Open) return;
        if (_pendingJoin != null) { var cmd = _pendingJoin; _pendingJoin = null; Send(cmd); }
        while (_socket != null && _socket.GetAvailablePacketCount() > 0)
        {
            _since = Time.GetTicksMsec();
            try
            {
                var msg = JsonSerializer.Deserialize<Notice>(_socket.GetPacket(), MatchProtocol.Json);
                if (msg == null) { LeaveOnline("空消息"); return; }
                Receive(msg);
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or System.Collections.Generic.KeyNotFoundException)
            { LeaveOnline("协议或数据不一致，" + e.Message); return; }
        }
        if (Online && !Finished) Send(new("input", Input: ReadPlayer()));
    }
    private void Receive(Notice n)
    {
        switch (n.Kind)
        {
            case "error": case "left": LeaveOnline(n.Message ?? "已退出房间"); return;
            case "waiting": _waiting = true; Waiting(n); break;
            case "preview": _waiting = false; TeamSelect(n); break;
            case "clock": Clock(n); break;
            case "start":
                var start = n.Start!;
                _selecting = false; ClosePage();
                _offlineBag = BagEnabled; _offlineNight = Field.Night;
                Online = true; LocalSide = n.Side;
                World = start.Begin(_data);
                BagEnabled = World.TrainerItemsEnabled;
                Field.Night = start.Setup.Rules.Night;
                Field.Climate.Bind(World);
                _switch = _pivot = null; _controls = new(); ResetItemInput(); _hud.Clear();
                SyncFighters(); Cry(LocalSide);
                GD.Print($"Online · side={LocalSide} size={World.TeamSize} items={BagEnabled} night={Field.Night} sky={World.Weather} field={World.Terrain} cry={_cry.Stream != null}");
                break;
            case "frames":
                for (int i = 0; i < n.Frames!.Length; i++)
                {
                    var before = Point(World.Units[LocalSide]);
                    World.Step(n.Frames[i]);
                    if (!World.Events.SequenceEqual(n.Events![i])) { LeaveOnline($"第 {World.Tick} 帧事件与服务器不一致"); return; }
                    RenderStep(BattleWorld.DeltaSeconds, before);
                }
                break;
        }
        if (n.State != null && MatchState.Read(World) != n.State) { LeaveOnline($"第 {n.State.Tick} 帧与服务器不一致，请检查数据版本"); return; }
        if (_testRole != null) ObserveCheck(n);
        if (Online && Finished) DisconnectRoom();
    }
}
