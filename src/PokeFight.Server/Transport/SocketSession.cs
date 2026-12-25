using System.Diagnostics;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using PokeFight.Core.Net;
using PokeFight.Server.Lobby;

namespace PokeFight.Server.Transport;

internal static class SocketSession
{
    public static async Task Run(HttpContext context, MatchLobby lobby, BattleTransport battle)
    {
        if (!context.WebSockets.IsWebSocketRequest) { context.Response.StatusCode = 400; return; }
        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        var output = Channel.CreateBounded<Notice>(90);
        var player = new Player(message => { if (!output.Writer.TryWrite(message)) stop.Cancel(); });
        var ticket = battle.Register(player);
        player.Send(new("udp", Port: battle.AdvertisedPort(context.Request.Host.Host), Ticket: ticket));
        async Task Write()
        {
            try
            {
                await foreach (var outgoing in output.Reader.ReadAllAsync(stop.Token))
                {
                    var notice = outgoing;
                    if (notice.Kind == "frames")
                    {
                        if (battle.Connected(player))
                        {
                            battle.Send(player, notice);
                            if (notice.State!.Phase != Core.Combat.BattlePhase.Finished) continue;
                            notice = new("result", State: notice.State);
                        }
                        else
                        {
                            // Automatic WebSocket fallback when UDP is blocked by NAT/firewall/FRP.
                            await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(notice, MatchProtocol.Json), WebSocketMessageType.Text, true, stop.Token);
                            if (notice.State!.Phase != Core.Combat.BattlePhase.Finished) continue;
                            notice = new("result", State: notice.State);
                        }
                    }
                    await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(notice, MatchProtocol.Json), WebSocketMessageType.Text, true, stop.Token);
                }
            }
            finally { stop.Cancel(); }
        }
        var writer = Write();
        var buffer = new byte[32768];
        var window = Stopwatch.StartNew();
        int packets = 0;
        try
        {
            while (!stop.IsCancellationRequested)
            {
                int used = 0;
                ValueWebSocketReceiveResult fragment;
                do
                {
                    if (used == buffer.Length) return;
                    fragment = await socket.ReceiveAsync(buffer.AsMemory(used), stop.Token);
                    if (fragment.MessageType != WebSocketMessageType.Text) return;
                    used += fragment.Count;
                } while (!fragment.EndOfMessage);
                if (window.ElapsedMilliseconds >= 1000) { packets = 0; window.Restart(); }
                if (++packets > 300) return;
                var cmd = JsonSerializer.Deserialize<Command>(buffer.AsSpan(0, used), MatchProtocol.Json);
                if (cmd == null || cmd.Kind is not ("join" or "quick" or "ranked" or "create" or "pick" or "input")) return;
                if (cmd.Kind == "input")
                {
                    if (cmd.Input is { } fi) lobby.Input(player, [new ClientInputPacket(cmd.InputTick, fi)], 0);
                }
                else lobby.Receive(player, cmd);
            }
        }
        catch (Exception e) when (e is JsonException or OperationCanceledException or WebSocketException) { }
        finally
        {
            battle.Remove(player, ticket);
            lobby.Leave(player);
            stop.Cancel();
            try { await writer; }
            catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
            if (socket.State == WebSocketState.CloseReceived)
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        }
    }
}
