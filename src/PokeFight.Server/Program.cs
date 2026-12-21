using PokeFight.Core.Data;
using PokeFight.Server.Lobby;
using PokeFight.Server.Transport;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(DataRegistry.Load(Path.Combine(AppContext.BaseDirectory, "data")));
builder.Services.AddSingleton<MatchLobby>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<MatchLobby>());
var app = builder.Build();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(10), KeepAliveTimeout = TimeSpan.FromSeconds(10) });
app.MapGet("/health", () => Results.Ok(new { tickRate = 60, updateRate = 30 }));
app.MapGet("/ws", SocketSession.Run);
app.Run();
