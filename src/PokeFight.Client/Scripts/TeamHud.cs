using System.Linq;
using Godot;
using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;

namespace PokeFight.Client;

internal partial class BattleHud
{
    internal static readonly Rect2 MapButton = new(232, 47, 145, 46), TimeButton = new(383, 47, 89, 46);
    internal static readonly Rect2 RuleButton = new(212, 117, 198, 36), FactorButton = new(420, 117, 232, 36);
    internal static readonly Rect2 EditTeamButton = new(662, 117, 168, 36);
    internal static readonly Rect2 SandboxButton = new(1024, 117, 180, 36);
    internal static readonly Rect2 OnlineButton = new(840, 117, 174, 36);
    internal static readonly Rect2 Three = new(478, 47, 150, 46), Four = new(790, 47, 184, 46), Six = new(634, 47, 150, 46), Confirm = new(916, 607, 288, 62);
    internal static readonly Rect2 Loadout = new(480, 333, 320, 42);
    private static Rect2 Card(int i, int side = 0) => new(76 + i * 190, side == 0 ? 383 : 160, 178, side == 0 ? 192 : 155);
    private static Rect2 Reserve(int i) => new(30, 209 + (i - 1) * 72, 184, 65);
    internal static int CardAt(Vector2 point)
    {
        for (int i = 0; i < 6; i++) if (Card(i).HasPoint(point)) return i;
        return -1;
    }
    internal static int ReserveAt(Vector2 point)
    {
        for (int i = 1; i <= 5; i++) if (Reserve(i).HasPoint(point)) return i;
        return 0;
    }
    private string SpeciesName(PokemonEntity u) => Game.CurrentData.Zh.SpeciesName(u.Build.Species.Id, SpeciesLabel(u.Build.Species));
    internal static string SpeciesLabel(Species species) => species.Id switch
    {
        "absol" => "阿勃梭鲁",
        "scizor" => "巨钳螳螂",
        "greninja" => "甲贺忍蛙",
        "galvantula" => "电蜘蛛",
        "tentacruel" => "毒刺水母",
        "charizard" => "喷火龙",
        "charizardmegax" => "喷火龙 X",
        "charizardmegay" => "喷火龙 Y",
        "absolmega" => "阿勃梭鲁",
        "absolmegaz" => "阿勃梭鲁 Z",
        "scizormega" => "巨钳螳螂",
        "greninjamega" => "甲贺忍蛙",
        "arcanine" => "风速狗",
        "garchomp" => "烈咬陆鲨",
        "pikachu" => "皮卡丘",
        "ferrothorn" => "坚果哑铃",
        "gengar" => "耿鬼",
        "blastoise" => "水箭龟",
        _ => species.Name
    };
    internal string MoveDisplayName(CompiledMoveDef move) => Game.CurrentData.Zh.MoveName(move.Id, MoveName(move));
    internal static string MoveName(CompiledMoveDef move) => move.Id switch
    {
        "helpinghand" => "帮手",
        "followme" => "看我嘛",
        "ragepowder" => "愤怒粉",
        "wideguard" => "广域防守",
        "quickguard" => "快速防守",
        "fakeout" => "击掌奇袭",
        "surf" => "冲浪",
        "discharge" => "放电",
        "terablast" => "太晶爆发",
        "suckerpunch" => "突袭",
        "aurasphere" => "波导弹",
        "thunderbolt" => "十万伏特",
        "earthquake" => "地震",
        "uturn" => "急速折返",
        "protect" => "守住",
        "stealthrock" => "隐形岩",
        "flipturn" => "快速折返",
        "spikes" => "撒菱",
        "voltswitch" => "伏特替换",
        "stickyweb" => "黏黏网",
        "toxicspikes" => "毒菱",
        "rapidspin" => "高速旋转",
        "fly" => "飞翔",
        "defog" => "清除浓雾",
        "trickroom" => "戏法空间",
        "psychicterrain" => "精神场地",
        "willowisp" => "鬼火",
        "sandstorm" => "沙暴",
        "reflect" => "反射壁",
        "tailwind" => "顺风",
        "snowscape" => "下雪",
        "auroraveil" => "极光幕",
        "blizzard" => "暴风雪",
        "grassyterrain" => "青草场地",
        "raindance" => "求雨",
        "thunder" => "打雷",
        "electricterrain" => "电气场地",
        "thunderwave" => "电磁波",
        "mistyterrain" => "薄雾场地",
        "lightscreen" => "光墙",
        "toxic" => "剧毒",
        "watergun" => "水枪",
        "sunnyday" => "大晴天",
        "solarbeam" => "日光束",
        "hurricane" => "暴风",
        "flamethrower" => "喷射火焰",
        _ => PowerName(move.Id) ?? move.Base.Name
    };
    internal static (string Name, Color Tint) Element(string id) => id switch
    {
        "Bug" => ("虫", new("bcdc67")),
        "Steel" => ("钢", new("b9cedf")),
        "Water" => ("水", new("6bc1ff")),
        "Poison" => ("毒", new("ee93fe")),
        "Dark" => ("恶", new("c296ff")),
        "Fire" => ("火", new("ff9562")),
        "Flying" => ("飞行", new("abbdff")),
        "Dragon" => ("龙", new("b6a1ff")),
        "Electric" => ("电", Gold),
        "Ghost" => ("幽灵", new("ce9fff")),
        "Ground" => ("地面", new("ffb979")),
        "Grass" => ("草", new("88e88b")),
        "Fighting" => ("格斗", new("ff9289")),
        "Psychic" => ("超能", new("fa88d6")),
        "Ice" => ("冰", new("8effff")),
        "Fairy" => ("妖精", new("ffbadc")),
        "Rock" => ("岩石", new("ecc97a")),
        _ => ("一般", Frost)
    };
    private static string Condition(PokemonEntity u) => u.Hp == 0 ? "倒下" : u.Build.Paralyzed ? "麻痹" : u.Build.Burned ? "灼伤" :
        u.Build.Status == MajorStatus.Sleep ? "睡眠" : u.Build.Status == MajorStatus.Freeze ? "冰冻" :
        u.Poison == PoisonKind.Toxic ? "剧毒" : u.Poison == PoisonKind.Regular ? "中毒" : "";
    private void Portrait(PokemonEntity u, float x, float y, float size)
    {
        var clip = Game.Clip(u);
        var tex = clip.Frames[(int)(Game.World.Tick * clip.Fps / 60) % clip.Frames.Length];
        var extent = tex.GetSize() * (size / Mathf.Max(tex.GetWidth(), tex.GetHeight()));
        DrawTextureRect(tex, new(new Vector2(x, y) - extent / 2, extent), false, u.Hp > 0 ? Colors.White : Colors.DimGray);
    }
    private void Button(Rect2 rect, string label, Color fill, Color ink)
    {
        Plate(rect.Position.X, rect.Position.Y, rect.Size.X, rect.Size.Y, fill);
        Text(label, rect.GetCenter().X, rect.GetCenter().Y + 7, 20, ink, true);
    }
    private void TeamPreview()
    {
        var world = Game.World;
        var picks = world.Teams[0].Order.ToList();
        bool ready = picks.Count == Game.Mode;
        Box(0, 0, 1280, 720, new("0713239a"));
        Plate(54, 28, 1172, 676, new("0b192df0"));
        Text("出战阵容", 76, 82, 33, Colors.White);
        Button(MapButton, "A  " + Game.Field.Name, new("21566b"), Frost);
        Button(TimeButton, "N  " + Game.Field.TimeLabel, new("283e55"), Gold);
        foreach (int n in new[] { 3, 6 }) Button(n == 3 ? Three : Six, $"6 选 {n}", Game.Mode == n ? Main.Sides[0] : new("263951"), Game.Mode == n ? Ink : Frost);
        Button(Four, "D   双打  6 选 4", Game.Mode == 4 ? Main.Sides[0] : new("263951"), Game.Mode == 4 ? Ink : Frost);
        int seconds = (world.PauseTicks + 59) / 60;
        Text("选队剩余", 1016, 77, 17, Frost);
        Text($"00:{seconds:00}", 1148, 82, 32, seconds <= 10 ? Main.Sides[1] : Gold, true);
        Bar(76, 109, 1128, 4, world.PauseTicks / (float)BattleWorld.PreviewTicks, Gold);
        Button(RuleButton, Game.FreeBattle ? "P   大乱斗 · 全开" : "P   竞技 · 四选二", new("283e55"), Game.FreeBattle ? Gold : Frost);
        Button(FactorButton, Game.GmaxCharizard ? "Y   喷火龙 · 超极巨" : "Y   喷火龙 · 普通极巨", new("283e55"), Game.GmaxCharizard ? Gold : Frost);
        Button(EditTeamButton, "编辑队伍  /  B", new("1c6c68"), Gold);
        Button(SandboxButton, "技能沙盒   /   F6", new("21566b"), Gold);
        Button(OnlineButton, "联机大厅   /   L", new("21566b"), Frost);
        Text("对方阵容    /    AI", 76, 145, 19, Main.Sides[1]);
        Text($"我的阵容    /    已选  {picks.Count}  /  {Game.Mode}", 76, 365, 21, Main.Sides[0]);
        Button(Loadout, Game.UseCustomTeam ? "我的队伍   /   T 切换常规预设" : Game.ClimateTeam ? "环境配招   /   T 切回常规" : "常规配招   /   T 切换环境配招", new("283e55"), Game.UseCustomTeam ? Gold : Frost);
        Text(Game.Mode == 4 ? "前两只首发   ·   第三、四只分别替补" : "己方卡片   /   滚轮选太晶属性   ·   中键切换太晶爆发", 831, 363, 15, Gold);
        for (int side = 1; side >= 0; side--)
            for (int i = 0; i < 6; i++)
            {
                var u = world.Teams[side].Roster[i];
                var rect = Card(i, side);
                float x = rect.Position.X, y = rect.Position.Y, h = rect.Size.Y;
                int rank = side == 0 ? picks.IndexOf(i) + 1 : 0;
                Color accent = rank == 1 ? Gold : Main.Sides[0];
                bool hover = side == 0 && Game.Hover == i;
                Plate(x, y, 178, h, rank > 0 ? accent : hover ? Frost : new("354962"));
                Plate(x + 2, y + 2, 174, h - 4, rank > 0 ? accent.Darkened(.78f) : hover ? new("334a65") : new("1c2d45"));
                if (side == 0)
                {
                    Text($"{i + 1}", x + 14, y + 26, 17, Frost);
                    var tera = Element(u.PlannedTera);
                    Text("晶·" + tera.Name, x + 36, y + 25, 14, tera.Tint);
                    if (rank > 0) Button(new(x + 97, y, 81, 34), Game.Mode == 4 ? (rank <= 2 ? $"首发 {rank}" : $"替补 {rank - 2}") : rank == 1 ? "首发" : $"#{rank}", accent, Ink);
                }
                Portrait(u, x + 89, y + h - 104, side == 1 ? 86 : 100);
                Text(SpeciesName(u), x + 89, y + h - 39, 20, Colors.White, true);
                var types = u.Build.Species.Types;
                for (int j = 0; j < types.Length; j++)
                {
                    var type = Element(types[j]);
                    float mid = x + 89 + (2 * j - types.Length + 1) * 32;
                    Plate(mid - 29, y + h - 31, 58, 23, type.Tint.Darkened(.69f));
                    Text(type.Name, mid, y + h - 14, 14, type.Tint, true);
                }
            }
        int focus = Game.Hover >= 0 ? Game.Hover : picks.Count > 0 ? picks[^1] : 0;
        var unit = world.Teams[0].Roster[focus];
        Text(SpeciesName(unit) + "    /    " + string.Join("     ", unit.Skills.Moves.Select(MoveDisplayName)), 76, 623, 19, Frost);
        PreviewBag(unit);
        Button(Confirm, ready ? "确认出战    Enter" : $"还需选择 {Game.Mode - picks.Count} 只", ready ? Gold : new("273c53"), ready ? Ink : Frost);
        if (Game.ItemMenu >= 0) ItemPicker();
    }
    private void TeamBar()
    {
        var w = Game.World;
        var team = w.Teams[Game.LocalSide];
        var hero = w.Units[Game.LocalSide];
        bool choose = Game.Choosing && hero.Hp == 0 && team.Alive > 0 && !w.Doubles;
        for (int side = 0; side < 2; side++)
        {
            var t = w.Teams[side ^ Game.LocalSide];
            var h = t.Hazards;
            var info = (h.Rocks ? "  隐形岩" : "") + (h.Spikes > 0 ? $"  撒菱×{h.Spikes}" : "") + (h.ToxicSpikes > 0 ? $"  毒菱×{h.ToxicSpikes}" : "") + (h.Web ? "  黏黏网" : "");
            Text($"{(side == 0 ? "我方" : "对方")}  {w.Alive(side ^ Game.LocalSide)}/{w.TeamSize}" + info, side == 0 ? 34 : 836, 136, 16, Colors.White, outline: true);
        }
        string prompt = w.Phase switch
        {
            BattlePhase.Finished => "对战结束",
            BattlePhase.FaintSwitchPause when w.Doubles => "自动补位",
            BattlePhase.FaintSwitchPause => choose && !Game.Watching ? "选择补位" : "等待补位",
            BattlePhase.SwitchReady => "准备中",
            _ when Game.PendingRevive >= 0 => "选择复活目标",
            _ when team.Bag.Target > 0 => $"复活中   /   F{team.Bag.Target}",
            _ when hero.Skills.PivotTicks > 0 => "游击换人",
            _ when team.Phase == SwitchPhase.Recalling => "收回中",
            _ when team.Phase == SwitchPhase.Deploying => "登场中",
            _ when team.Alive < 2 => "无可用替补",
            _ when w.Trapped(Game.LocalSide) => "束缚 · 禁止切换",
            _ when team.Cooldown > 0 => $"换人冷却   {team.Cooldown / 60f:F1}s",
            _ => w.CanRecall(Game.LocalSide) ? "备战   /   可切换" : "暂不可切换"
        };
        Plate(30, 165, 184, 38, Ink);
        Text(prompt, 122, 191, 17, Gold, true);
        for (int i = 1; i < team.Members.Count; i++)
        {
            var u = team.Members[i];
            var rect = Reserve(i);
            float x = rect.Position.X, y = rect.Position.Y;
            bool reviving = team.Bag.Target == i || Game.PendingRevive >= 0 && u.Hp == 0;
            bool marked = reviving || team.Selected == i || !choose && team.PivotChoice == i;
            var tint = Element(u.Build.SingleType ?? u.Build.Species.Types[0]).Tint;
            Plate(x, y, 184, 65, marked ? new("544327") : Ink);
            Box(x, y + 5, 4, 55, tint);
            Portrait(u, x + 35, y + 32, 50);
            Text($"F{i}", x + 65, y + 23, 15, marked ? Gold : Main.Sides[0]);
            FitText(SpeciesName(u), x + 96, y + 23, 15, 84, Frost);
            Bar(x + 66, y + 32, 106, 7, (float)u.Hp / u.MaxHp, tint);
            Text(reviving ? team.Bag.Target == i ? "复活中" : "可复活" : marked ? team.Selected == i ? "出战" : "预选" : Condition(u), x + 66, y + 57, 13, Gold);
            Text($"{u.Hp}/{u.MaxHp}", x + 135, y + 57, 13, Frost, true);
        }
        string hint = choose ? "点击或按对应 F 键补位" : w.Doubles ? "Ctrl + F1  预选替补" : "Ctrl + F1–F5  预选替补";
        if (Game.PendingRevive >= 0) hint = "选择倒下成员 · 再按道具取消";
        if (!Game.Watching && !Game.Finished && (choose || team.Alive > 1 || Game.PendingRevive >= 0)) Text(hint, 32, 221 + 72 * (team.Members.Count - 1), 15, Colors.White, outline: true);
        if (Game.Choosing || w.Phase == BattlePhase.SwitchReady || hero.Skills.PivotTicks > 0)
        {
            string label = w.Phase == BattlePhase.SwitchReady ? "准备继续" : choose ? Game.Watching ? "我方正在补位" : "选择补位成员" : Game.Choosing ? w.Doubles ? "替补自动登场" : "等待补位" : "游击 · 超时自动换人";
            int ticks = w.Phase == BattlePhase.Active ? hero.Skills.PivotTicks : w.PauseTicks;
            Plate(465, 155, 350, 62, Ink);
            Text($"{label}    {ticks / 60f:F1}s", 640, 195, 23, Gold, true);
        }
    }
}
