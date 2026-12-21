using PokeFight.Core.Data;
using PokeFight.Server.Lobby;
using PokeFight.Server.Transport;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(DataRegistry.Load(Path.Combine(AppContext.BaseDirectory, "data")));
builder.Services.AddSingleton<MatchLobby>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<MatchLobby>());
builder.Services.AddSingleton<BattleTransport>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<BattleTransport>());
var app = builder.Build();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(10), KeepAliveTimeout = TimeSpan.FromSeconds(10) });
app.MapGet("/health", (BattleTransport battle) => Results.Ok(new { tickRate = 60, updateRate = 30, udpPort = battle.Port }));
app.MapGet("/ws", SocketSession.Run);
app.Run();
