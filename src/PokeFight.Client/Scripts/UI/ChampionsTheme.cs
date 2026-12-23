using Godot;

namespace PokeFight.Client;

internal static class ChampionsTheme
{
    public static readonly Color StadiumBg = new("071324e8");
    public static readonly Color HeaderBg = new("0c1d34f6");
    public static readonly Color CardBg = new("10223bf2");
    public static readonly Color CardAltBg = new("162c49f2");
    public static readonly Color CardBorder = new("28486b");
    public static readonly Color CardBorderBright = new("4ad9cc");
    public static readonly Color Cyan = new("46e6d4");
    public static readonly Color CyanHover = new("87f9ec");
    public static readonly Color Gold = new("ffd666");
    public static readonly Color GoldDark = new("4d3910");
    public static readonly Color Crimson = new("ff6b62");
    public static readonly Color Green = new("5ef2a6");
    public static readonly Color TextPrimary = new("f4f8fc");
    public static readonly Color TextMuted = new("9fb8cf");

    public static StyleBoxFlat Card(Color bg, Color? border = null, int radius = 12, int borderWidth = 1)
    {
        var style = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border ?? CardBorder,
        };
        style.SetCornerRadiusAll(radius);
        style.SetBorderWidthAll(borderWidth);
        style.SetContentMarginAll(6);
        return style;
    }

    public static StyleBoxFlat Pill(Color bg, int radius = 8)
    {
        var style = new StyleBoxFlat { BgColor = bg };
        style.SetCornerRadiusAll(radius);
        style.SetContentMarginAll(3);
        return style;
    }

    public static Color TierColor(string tier) => tier switch
    {
        "AG" => new("ff526c"),
        "Uber" or "DUber" => new("ff8243"),
        "OU" or "DOU" => new("ffd15c"),
        "UUBL" or "DUU" or "OUBL" => new("9be564"),
        "UU" or "RUBL" => new("5ce1e6"),
        "RU" or "NUBL" or "NU" or "PUBL" => new("88b4ff"),
        _ => new("9fb8cf")
    };

    public static Color RankColor(string rankTier) => rankTier switch
    {
        "冠军球" => new("ffd859"),
        "大师球" => new("d186ff"),
        "高级球" => new("ffaa4f"),
        "超级球" => new("59c4ff"),
        _ => new("a8c1d6")
    };

    public static Color BondColor(int level) => level switch
    {
        5 => new("ff73b6"),
        4 => new("ff9982"),
        3 => new("ffd666"),
        2 => new("6ce8b2"),
        _ => new("8ea8bf")
    };
}
