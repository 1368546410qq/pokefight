using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using PokeFight.Core.Profiles;
using File = System.IO.File;

namespace PokeFight.Client;

internal sealed class LocalTrainerProfile
{
    public string DisplayName { get; set; } = "训练家";
    public string TrainerSprite { get; set; } = "red";
    public int OfflineWins { get; set; }
    public int OfflineLosses { get; set; }
    public Dictionary<string, SpeciesBond> Bonds { get; set; } = new(StringComparer.Ordinal);
}

internal sealed class ProfileService
{
    private static readonly System.Net.Http.HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private static string LocalPath => ProjectSettings.GlobalizePath("user://trainer_profile.json");

    public LocalTrainerProfile Local { get; private set; } = new();
    public string? Token { get; private set; }
    public string? Username { get; private set; }
    public string DisplayName => _onlineDisplayName ?? Local.DisplayName;
    public string TrainerSprite => _onlineSprite ?? Local.TrainerSprite;
    public int Rating { get; private set; } = RankSystem.InitialRating;
    public string RankTier { get; private set; } = RankSystem.GetRankTier(RankSystem.InitialRating);
    public int Wins { get; private set; }
    public int Losses { get; private set; }
    public bool IsLoggedIn => !string.IsNullOrEmpty(Token);
    public Dictionary<string, SpeciesBond> ActiveBonds => _onlineBonds ?? Local.Bonds;

    private string? _onlineDisplayName;
    private string? _onlineSprite;
    private Dictionary<string, SpeciesBond>? _onlineBonds;

    public ProfileService() => LoadLocal();

    public void LoadLocal()
    {
        try
        {
            if (File.Exists(LocalPath))
                Local = JsonSerializer.Deserialize<LocalTrainerProfile>(File.ReadAllText(LocalPath), JsonOpts) ?? new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Local = new();
        }
        if (!TrainerCatalog.IsValid(Local.TrainerSprite)) Local.TrainerSprite = "red";
    }

    public void SaveLocal()
    {
        try
        {
            File.WriteAllText(LocalPath + ".tmp", JsonSerializer.Serialize(Local, JsonOpts));
            File.Move(LocalPath + ".tmp", LocalPath, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public int GetFriendship(string speciesId) =>
        ActiveBonds.TryGetValue(speciesId, out var bond) ? bond.Friendship : FriendshipRules.Initial;

    public SpeciesBond GetBond(string speciesId) =>
        ActiveBonds.TryGetValue(speciesId, out var bond) ? bond : new SpeciesBond();

    public void SetOfflineTrainer(string displayName, string spriteId)
    {
        if (!string.IsNullOrWhiteSpace(displayName))
            Local.DisplayName = displayName.Trim().Length > 16 ? displayName.Trim()[..16] : displayName.Trim();
        if (TrainerCatalog.IsValid(spriteId)) Local.TrainerSprite = spriteId;
        SaveLocal();
    }

    public FriendshipGain[] RecordOfflineMatch(bool won, IEnumerable<string> speciesIds)
    {
        if (won) Local.OfflineWins++; else Local.OfflineLosses++;
        var gains = new List<FriendshipGain>();
        foreach (string id in speciesIds.Distinct(StringComparer.Ordinal))
        {
            var before = Local.Bonds.GetValueOrDefault(id, new SpeciesBond());
            var after = FriendshipRules.ApplyBattle(before, won);
            Local.Bonds[id] = after;
            gains.Add(new(id, before.Friendship, after.Friendship, after.Friendship - before.Friendship, after.Battles));
        }
        SaveLocal();
        return gains.ToArray();
    }

    public void ApplyOnlineUpdate(int? newRating, string? rankTier, FriendshipGain[]? gains)
    {
        if (newRating is int r) Rating = r;
        if (!string.IsNullOrEmpty(rankTier)) RankTier = rankTier;
        if (gains != null && _onlineBonds != null)
        {
            foreach (var g in gains)
            {
                var prev = _onlineBonds.GetValueOrDefault(g.SpeciesId, new SpeciesBond());
                _onlineBonds[g.SpeciesId] = new(g.Battles, prev.Wins + (g.Delta >= FriendshipRules.WinGain ? 1 : 0), g.After);
            }
        }
    }

    public void Logout()
    {
        Token = null;
        Username = null;
        _onlineDisplayName = null;
        _onlineSprite = null;
        _onlineBonds = null;
    }

    public static string HttpBaseFromWs(string wsAddress)
    {
        try
        {
            var uri = new Uri(wsAddress);
            string scheme = uri.Scheme == "wss" ? "https" : "http";
            return $"{scheme}://{uri.Authority}";
        }
        catch (UriFormatException)
        {
            return "http://127.0.0.1:3000";
        }
    }

    private sealed record AuthDto(bool Ok, string Message, string? Token, ProfileDto? Profile);
    private sealed record ProfileDto(string Username, string DisplayName, string TrainerSprite, int Rating, string RankTier, int Wins, int Losses, Dictionary<string, SpeciesBond>? Bonds);

    private void ApplyDto(string? token, ProfileDto p)
    {
        Token = token ?? Token;
        Username = p.Username;
        _onlineDisplayName = p.DisplayName;
        _onlineSprite = p.TrainerSprite;
        Rating = p.Rating;
        RankTier = p.RankTier;
        Wins = p.Wins;
        Losses = p.Losses;
        _onlineBonds = p.Bonds ?? new(StringComparer.Ordinal);
        Local.DisplayName = p.DisplayName;
        Local.TrainerSprite = p.TrainerSprite;
        SaveLocal();
    }

    public async Task<(bool Ok, string Message)> RegisterAsync(string wsAddress, string username, string password, string displayName, string sprite)
    {
        try
        {
            string url = HttpBaseFromWs(wsAddress) + "/api/auth/register";
            string body = JsonSerializer.Serialize(new { username, password, displayName, trainerSprite = sprite }, JsonOpts);
            using var resp = await Http.PostAsync(url, new StringContent(body, Encoding.UTF8, "application/json"));
            string text = await resp.Content.ReadAsStringAsync();
            var dto = JsonSerializer.Deserialize<AuthDto>(text, JsonOpts);
            if (resp.IsSuccessStatusCode && dto is { Ok: true, Profile: not null })
            {
                ApplyDto(dto.Token, dto.Profile);
                return (true, dto.Message);
            }
            return (false, dto?.Message ?? $"注册失败 ({(int)resp.StatusCode})");
        }
        catch (Exception e) { return (false, $"连接服务器失败：{e.Message}"); }
    }

    public async Task<(bool Ok, string Message)> LoginAsync(string wsAddress, string username, string password)
    {
        try
        {
            string url = HttpBaseFromWs(wsAddress) + "/api/auth/login";
            string body = JsonSerializer.Serialize(new { username, password }, JsonOpts);
            using var resp = await Http.PostAsync(url, new StringContent(body, Encoding.UTF8, "application/json"));
            if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized) return (false, "用户名或密码错误");
            string text = await resp.Content.ReadAsStringAsync();
            var dto = JsonSerializer.Deserialize<AuthDto>(text, JsonOpts);
            if (resp.IsSuccessStatusCode && dto is { Ok: true, Profile: not null })
            {
                ApplyDto(dto.Token, dto.Profile);
                return (true, dto.Message);
            }
            return (false, dto?.Message ?? $"登录失败 ({(int)resp.StatusCode})");
        }
        catch (Exception e) { return (false, $"连接服务器失败：{e.Message}"); }
    }

    public async Task<(bool Ok, string Message)> UpdateTrainerAsync(string wsAddress, string displayName, string sprite)
    {
        SetOfflineTrainer(displayName, sprite);
        if (!IsLoggedIn) return (true, "已保存本地训练家形象");
        try
        {
            string url = HttpBaseFromWs(wsAddress) + "/api/profile/trainer";
            string body = JsonSerializer.Serialize(new { displayName, trainerSprite = sprite }, JsonOpts);
            using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
            using var resp = await Http.SendAsync(req);
            string text = await resp.Content.ReadAsStringAsync();
            var dto = JsonSerializer.Deserialize<AuthDto>(text, JsonOpts);
            if (resp.IsSuccessStatusCode && dto is { Ok: true, Profile: not null })
            {
                ApplyDto(Token, dto.Profile);
                return (true, "云端训练家名片已更新");
            }
            return (false, dto?.Message ?? $"更新失败 ({(int)resp.StatusCode})");
        }
        catch (Exception e) { return (false, $"已保存本地，云端同步失败：{e.Message}"); }
    }

    public async Task<(TrainerSummary[] Entries, string Error)> FetchLeaderboardAsync(string wsAddress)
    {
        try
        {
            string url = HttpBaseFromWs(wsAddress) + "/api/leaderboard";
            string text = await Http.GetStringAsync(url);
            var list = JsonSerializer.Deserialize<TrainerSummary[]>(text, JsonOpts) ?? [];
            return (list, "");
        }
        catch (Exception e) { return ([], $"获取排行榜失败：{e.Message}"); }
    }
}
