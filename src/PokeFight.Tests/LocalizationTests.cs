using PokeFight.Core.Data;
using PokeFight.Core.Teams;
using Xunit;
using static PokeFight.Tests.SkillFixture;

namespace PokeFight.Tests;

public class LocalizationTests
{
    [Fact]
    public void GeneratedChineseDictionaryCoversCatalog()
    {
        var zh = Data.Zh;
        Assert.Equal(Data.Species.Count, zh.Species.Count);
        Assert.Equal(Data.Moves.Count, zh.Moves.Count);
        Assert.Equal(Data.Abilities.Count, zh.Abilities.Count);
        Assert.Equal(Data.Items.Count, zh.Items.Count);
        Assert.Equal(25, zh.Natures.Count);
        Assert.Equal(19, zh.Types.Count);

        Assert.Equal("喷火龙", zh.SpeciesName("charizard"));
        Assert.Equal("十万伏特", zh.MoveName("thunderbolt"));
        Assert.False(string.IsNullOrWhiteSpace(zh.MoveVfx("thunderbolt")));
        Assert.Equal("固执", zh.NatureName("adamant"));
        Assert.Contains("+攻击", zh.NatureSummary("adamant"));
        Assert.Equal("火", zh.TypeName("Fire"));
        Assert.Equal("星晶", zh.TypeName("Stellar"));
    }

    [Fact]
    public void DualLanguageSearchMatchesChineseEnglishAndDexNumber()
    {
        Assert.True(Localization.MatchesQuery("charizard", "Charizard", "喷火龙", 6, "喷火"));
        Assert.True(Localization.MatchesQuery("charizard", "Charizard", "喷火龙", 6, "chariz"));
        Assert.True(Localization.MatchesQuery("charizard", "Charizard", "喷火龙", 6, "6"));
        Assert.True(Localization.MatchesQuery("charizard", "Charizard", "喷火龙", 6, "0006"));
        Assert.False(Localization.MatchesQuery("charizard", "Charizard", "喷火龙", 6, "皮卡丘"));
    }

    [Fact]
    public void ShowdownCodecExportsEnglishAndImportsChineseNames()
    {
        var codec = new Showdown(Data);
        var starter = codec.Import(Showdown.Starter);
        string exported = codec.Export(starter);
        Assert.Contains("Absol @ Life Orb", exported);
        Assert.Contains("- Thunderbolt", exported);

        string zhTeam = """
            阿勃梭鲁 @ 生命宝珠
            特性: 压迫感
            太晶属性: 恶
            固执性格
            - 十万伏特
            - 突袭
            - 冰冻光束
            - 守住

            巨钳螳螂 @ 吃剩的东西
            特性: 虫之预感
            - 子弹拳
            - 急速折返
            - 近身战
            - 守住

            甲贺忍蛙
            特性: 激流
            - 冲浪
            - 冰冻光束
            - 急速折返
            - 守住

            电蜘蛛
            特性: 复眼
            - 十万伏特
            - 伏特替换
            - 黏黏网
            - 守住

            毒刺水母
            特性: 恒净之躯
            - 冲浪
            - 高速旋转
            - 剧毒
            - 守住

            喷火龙 @ 厚底靴
            特性: 猛火
            - 喷射火焰
            - 空气之刃
            - 地震
            - 守住
            """;
        var parsed = codec.Import(zhTeam);
        Assert.Equal("absol", parsed[0].Species);
        Assert.Equal("lifeorb", parsed[0].Item);
        Assert.Equal("adamant", parsed[0].Nature);
        Assert.Contains("thunderbolt", parsed[0].Moves);
        Assert.Equal("charizard", parsed[5].Species);
        Assert.Equal("heavydutyboots", parsed[5].Item);
    }
}
