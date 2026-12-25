using PokeFight.Core.Data;
using PokeFight.Server.Accounts;
using PokeFight.Server.Lobby;
using PokeFight.Server.Transport;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(DataRegistry.Load(Path.Combine(AppContext.BaseDirectory, "data")));
builder.Services.AddSingleton<AccountStore>();
builder.Services.AddSingleton<MatchLobby>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<MatchLobby>());
builder.Services.AddSingleton<BattleTransport>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<BattleTransport>());
var app = builder.Build();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(10), KeepAliveTimeout = TimeSpan.FromSeconds(10) });
app.MapGet("/health", (BattleTransport battle) => Results.Ok(new { tickRate = 60, updateRate = 30, udpPort = battle.Port, publicUdpPort = battle.PublicPort }));

app.MapPost("/api/auth/register", (AuthRequest req, AccountStore accounts) =>
{
    var res = accounts.Register(req.Username, req.Password, req.DisplayName, req.TrainerSprite);
    return res.Ok ? Results.Ok(res) : Results.BadRequest(res);
});
app.MapPost("/api/auth/login", (AuthRequest req, AccountStore accounts) =>
{
    var res = accounts.Login(req.Username, req.Password);
    return res.Ok ? Results.Ok(res) : Results.Unauthorized();
});
app.MapGet("/api/profile/me", (HttpRequest req, AccountStore accounts) =>
{
    string? token = req.Headers.Authorization.FirstOrDefault()?.Replace("Bearer ", "", StringComparison.OrdinalIgnoreCase);
    var profile = accounts.GetByToken(token);
    return profile is null ? Results.Unauthorized() : Results.Ok(profile);
});
app.MapPost("/api/profile/trainer", (HttpRequest req, TrainerUpdateRequest body, AccountStore accounts) =>
{
    string? token = req.Headers.Authorization.FirstOrDefault()?.Replace("Bearer ", "", StringComparison.OrdinalIgnoreCase);
    var res = accounts.UpdateTrainer(token, body.DisplayName, body.TrainerSprite);
    return res.Ok ? Results.Ok(res) : Results.BadRequest(res);
});
app.MapGet("/api/leaderboard", (AccountStore accounts) => Results.Ok(accounts.Leaderboard()));

app.MapGet("/ws", SocketSession.Run);
app.Run();

internal sealed record AuthRequest(string Username, string Password, string? DisplayName = null, string? TrainerSprite = null);
internal sealed record TrainerUpdateRequest(string? DisplayName = null, string? TrainerSprite = null);
