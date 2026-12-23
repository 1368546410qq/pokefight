namespace PokeFight.Core.Profiles;

public sealed record SpeciesBond(int Battles = 0, int Wins = 0, int Friendship = FriendshipRules.Initial)
{
    public int BondLevel => FriendshipRules.LevelOf(Friendship);
    public string BondTitle => FriendshipRules.TitleOf(Friendship);
}

public static class FriendshipRules
{
    public const int Initial = 70;
    public const int Max = 255;
    public const int WinGain = 12;
    public const int LossGain = 6;
    public const int SoulPartnerThreshold = 250;

    public static int LevelOf(int friendship) => friendship switch
    {
        >= 250 => 5,
        >= 200 => 4,
        >= 150 => 3,
        >= 100 => 2,
        _ => 1
    };

    public static string TitleOf(int friendship) => LevelOf(friendship) switch
    {
        5 => "灵魂搭档",
        4 => "挚友",
        3 => "信赖",
        2 => "默契",
        _ => "初识"
    };

    public static SpeciesBond ApplyBattle(SpeciesBond current, bool won)
    {
        int gain = won ? WinGain : LossGain;
        int next = Math.Clamp(current.Friendship + gain, 0, Max);
        return new(current.Battles + 1, current.Wins + (won ? 1 : 0), next);
    }
}

public static class RankSystem
{
    public const int InitialRating = 1000;

    public static string GetRankTier(int rating) => rating switch
    {
        >= 1700 => "冠军球",
        >= 1500 => "大师球",
        >= 1300 => "高级球",
        >= 1100 => "超级球",
        _ => "新手球"
    };

    public static int CalculateEloDelta(int playerRating, int opponentRating, bool won, int k = 32)
    {
        double expected = 1.0 / (1.0 + Math.Pow(10.0, (opponentRating - playerRating) / 400.0));
        double score = won ? 1.0 : 0.0;
        return (int)Math.Round(k * (score - expected));
    }
}

public sealed record TrainerOption(string Id, string Name);

public static class TrainerCatalog
{
    public static readonly IReadOnlyList<TrainerOption> All =
    [
        new("red", "赤红"),
        new("blue", "青绿"),
        new("leaf", "碧蓝"),
        new("ethan", "阿响"),
        new("lyra", "琴音"),
        new("silver", "小银"),
        new("brendan", "佑树"),
        new("may", "小遥"),
        new("lucas", "明辉"),
        new("dawn", "小光"),
        new("barry", "阿驯"),
        new("hilbert", "斗也"),
        new("hilda", "斗子"),
        new("nate", "共平"),
        new("rosa", "芽衣"),
        new("n", "N"),
        new("calem", "卡鲁穆"),
        new("serena", "莎莉娜"),
        new("elio", "小阳"),
        new("selene", "美月"),
        new("victor", "小胜"),
        new("gloria", "小优"),
        new("florian-s", "小春"),
        new("juliana-s", "小青"),
        new("brock", "小刚"),
        new("misty", "小霞"),
        new("giovanni", "坂木"),
        new("lance", "阿渡"),
        new("steven", "大吾"),
        new("wallace", "米可利"),
        new("cynthia", "竹兰"),
        new("alder", "阿戴克"),
        new("iris", "艾莉丝"),
        new("diantha", "卡露乃"),
        new("leon", "丹帝"),
        new("raihan", "奇巴纳"),
        new("marnie", "玛俐"),
        new("lillie", "莉莉艾"),
        new("lusamine", "露莎米奈"),
        new("guzma", "古兹马"),
        new("nemona", "妮莫"),
        new("arven", "派帕"),
        new("penny", "牡丹"),
        new("kieran", "乌栗"),
        new("carmine", "丹瑜"),
        new("volo", "望罗"),
        new("akari", "小照"),
        new("rei", "明耀"),
        new("caitlin", "嘉德丽雅"),
        new("acetrainer", "精英训练家"),
        new("acetrainerf", "精英训练家·女"),
        new("youngster", "短裤小子"),
        new("lass", "迷你裙")
    ];

    public static bool IsValid(string? id) => id != null && All.Any(t => t.Id == id);
    public static string NameOf(string? id) => All.FirstOrDefault(t => t.Id == id)?.Name ?? "赤红";
}

public sealed record TrainerSummary(
    string Username,
    string DisplayName,
    string TrainerSprite,
    int Rating,
    string RankTier,
    int Wins,
    int Losses);

public sealed record FriendshipGain(
    string SpeciesId,
    int Before,
    int After,
    int Delta,
    int Battles);
