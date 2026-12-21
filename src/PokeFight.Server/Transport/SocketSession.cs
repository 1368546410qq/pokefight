using System.Diagnostics;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using PokeFight.Core.Net;
using PokeFight.Server.Lobby;

namespace PokeFight.Server.Transport;

internal static class SocketSession
{
    public static async Task Run(HttpContext context, MatchLobby lobby)
    {
        if (!context.WebSockets.IsWebSocketRequest) { context.Response.StatusCode = 400; return; }
        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        var output = Channel.CreateBounded<Notice>(90);
        var player = new Player(message => { if (!output.Writer.TryWrite(message)) stop.Cancel(); });
        async Task Write()
        {
            try
            {
                await foreach (var notice in output.Reader.ReadAllAsync(stop.Token))
                    await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(notice, MatchProtocol.Json), WebSocketMessageType.Text, true, stop.Token);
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
                if (++packets > 180) return;
                var cmd = JsonSerializer.Deserialize<Command>(buffer.AsSpan(0, used), MatchProtocol.Json);
                if (cmd == null) return;
                lobby.Receive(player, cmd);
            }
        }
        catch (Exception e) when (e is JsonException or OperationCanceledException or WebSocketException) { }
        finally
        {
            lobby.Leave(player);
            stop.Cancel();
            try { await writer; }
            catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
            if (socket.State == WebSocketState.CloseReceived)
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        }
    }
}
