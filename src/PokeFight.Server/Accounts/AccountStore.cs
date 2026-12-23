using System.Security.Cryptography;
using System.Text.Json;
using PokeFight.Core.Profiles;

namespace PokeFight.Server.Accounts;

public sealed class AccountRecord
{
    public string Username { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string PasswordSalt { get; set; } = "";
    public string TrainerSprite { get; set; } = "red";
    public int Rating { get; set; } = RankSystem.InitialRating;
    public int Wins { get; set; }
    public int Losses { get; set; }
    public Dictionary<string, SpeciesBond> Bonds { get; set; } = new(StringComparer.Ordinal);
}

public sealed record AuthResult(bool Ok, string Message, string? Token = null, AccountProfileDto? Profile = null);
public sealed record AccountProfileDto(
    string Username,
    string DisplayName,
    string TrainerSprite,
    int Rating,
    string RankTier,
    int Wins,
    int Losses,
    Dictionary<string, SpeciesBond> Bonds);

public sealed record MatchAccountUpdate(
    string Username,
    int RatingDelta,
    int NewRating,
    string RankTier,
    FriendshipGain[] FriendshipGains);

public sealed class AccountStore
{
    private readonly Lock _gate = new();
    private readonly string _filePath;
    private readonly Dictionary<string, AccountRecord> _accounts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _tokens = new(StringComparer.Ordinal);

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public AccountStore(string? filePath = null)
    {
        string? env = Environment.GetEnvironmentVariable("POKEFIGHT_ACCOUNT_FILE");
        _filePath = !string.IsNullOrWhiteSpace(filePath)
            ? filePath
            : !string.IsNullOrWhiteSpace(env)
                ? env
                : Path.Combine(AppContext.BaseDirectory, "data", "server_accounts.json");
        Load();
    }

    private void Load()
    {
        if (!File.Exists(_filePath)) return;
        try
        {
            var list = JsonSerializer.Deserialize<List<AccountRecord>>(File.ReadAllText(_filePath), JsonOpts);
            if (list == null) return;
            foreach (var acc in list)
                if (!string.IsNullOrWhiteSpace(acc.Username))
                    _accounts[acc.Username] = acc;
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
    }

    private void SaveUnsafe()
    {
        string? dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = _filePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_accounts.Values.ToList(), JsonOpts));
        File.Move(tmp, _filePath, true);
    }

    private static string HashPassword(string password, byte[] salt)
    {
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 60_000, HashAlgorithmName.SHA256, 32);
        return Convert.ToBase64String(hash);
    }

    private static AccountProfileDto ToDto(AccountRecord a) => new(
        a.Username,
        a.DisplayName,
        a.TrainerSprite,
        a.Rating,
        RankSystem.GetRankTier(a.Rating),
        a.Wins,
        a.Losses,
        new(a.Bonds, StringComparer.Ordinal));

    public static TrainerSummary ToSummary(AccountRecord a) => new(
        a.Username,
        a.DisplayName,
        a.TrainerSprite,
        a.Rating,
        RankSystem.GetRankTier(a.Rating),
        a.Wins,
        a.Losses);

    public AuthResult Register(string username, string password, string? displayName, string? trainerSprite)
    {
        username = (username ?? "").Trim();
        if (username.Length is < 2 or > 20 || !username.All(c => char.IsLetterOrDigit(c) || c is '_' or '-'))
            return new(false, "用户名需为 2–20 位字母、数字、下划线或短横线");
        if (string.IsNullOrEmpty(password) || password.Length < 4 || password.Length > 64)
            return new(false, "密码长度需为 4–64 位");
        string sprite = TrainerCatalog.IsValid(trainerSprite) ? trainerSprite! : "red";
        string nick = string.IsNullOrWhiteSpace(displayName) ? username : displayName.Trim();
        if (nick.Length > 16) nick = nick[..16];

        lock (_gate)
        {
            if (_accounts.ContainsKey(username)) return new(false, "该用户名已被注册");
            byte[] salt = RandomNumberGenerator.GetBytes(16);
            var record = new AccountRecord
            {
                Username = username,
                DisplayName = nick,
                PasswordSalt = Convert.ToBase64String(salt),
                PasswordHash = HashPassword(password, salt),
                TrainerSprite = sprite,
                Rating = RankSystem.InitialRating
            };
            _accounts[username] = record;
            string token = Guid.NewGuid().ToString("N");
            _tokens[token] = username;
            SaveUnsafe();
            return new(true, "注册成功", token, ToDto(record));
        }
    }

    public AuthResult Login(string username, string password)
    {
        username = (username ?? "").Trim();
        lock (_gate)
        {
            if (!_accounts.TryGetValue(username, out var record))
                return new(false, "用户名或密码错误");
            byte[] salt = Convert.FromBase64String(record.PasswordSalt);
            string computed = HashPassword(password ?? "", salt);
            if (!CryptographicOperations.FixedTimeEquals(
                    Convert.FromBase64String(computed),
                    Convert.FromBase64String(record.PasswordHash)))
                return new(false, "用户名或密码错误");
            string token = Guid.NewGuid().ToString("N");
            _tokens[token] = record.Username;
            return new(true, "登录成功", token, ToDto(record));
        }
    }

    public AccountProfileDto? GetByToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        lock (_gate)
        {
            if (!_tokens.TryGetValue(token, out var user) || !_accounts.TryGetValue(user, out var record))
                return null;
            return ToDto(record);
        }
    }

    public TrainerSummary? ResolveSummary(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        lock (_gate)
        {
            if (!_tokens.TryGetValue(token, out var user) || !_accounts.TryGetValue(user, out var record))
                return null;
            return ToSummary(record);
        }
    }

    public int GetFriendship(string username, string speciesId)
    {
        lock (_gate)
        {
            if (_accounts.TryGetValue(username, out var record) && record.Bonds.TryGetValue(speciesId, out var bond))
                return bond.Friendship;
            return FriendshipRules.Initial;
        }
    }

    public AuthResult UpdateTrainer(string? token, string? displayName, string? trainerSprite)
    {
        if (string.IsNullOrWhiteSpace(token)) return new(false, "请先登录");
        lock (_gate)
        {
            if (!_tokens.TryGetValue(token, out var user) || !_accounts.TryGetValue(user, out var record))
                return new(false, "登录已失效，请重新登录");
            if (!string.IsNullOrWhiteSpace(displayName))
            {
                string nick = displayName.Trim();
                record.DisplayName = nick.Length > 16 ? nick[..16] : nick;
            }
            if (!string.IsNullOrWhiteSpace(trainerSprite) && TrainerCatalog.IsValid(trainerSprite))
                record.TrainerSprite = trainerSprite;
            SaveUnsafe();
            return new(true, "训练家名片已更新", token, ToDto(record));
        }
    }

    public List<TrainerSummary> Leaderboard(int limit = 20)
    {
        lock (_gate)
        {
            return _accounts.Values
                .OrderByDescending(a => a.Rating)
                .ThenByDescending(a => a.Wins)
                .Take(Math.Clamp(limit, 1, 100))
                .Select(ToSummary)
                .ToList();
        }
    }

    public MatchAccountUpdate? RecordMatch(string username, bool won, bool draw, bool ranked, int opponentRating, IEnumerable<string> speciesIds)
    {
        lock (_gate)
        {
            if (!_accounts.TryGetValue(username, out var record)) return null;
            int delta = 0;
            if (!draw)
            {
                if (won) record.Wins++;
                else record.Losses++;
                if (ranked)
                {
                    delta = RankSystem.CalculateEloDelta(record.Rating, opponentRating, won);
                    record.Rating = Math.Max(0, record.Rating + delta);
                }
            }
            var gains = new List<FriendshipGain>();
            foreach (string id in speciesIds.Distinct(StringComparer.Ordinal))
            {
                var before = record.Bonds.GetValueOrDefault(id, new SpeciesBond());
                var after = FriendshipRules.ApplyBattle(before, won);
                record.Bonds[id] = after;
                gains.Add(new(id, before.Friendship, after.Friendship, after.Friendship - before.Friendship, after.Battles));
            }
            SaveUnsafe();
            return new(record.Username, delta, record.Rating, RankSystem.GetRankTier(record.Rating), gains.ToArray());
        }
    }
}
