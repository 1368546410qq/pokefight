using System;
using System.Linq;
using Godot;
using PokeFight.Core.Profiles;

namespace PokeFight.Client;

public partial class Main
{
    private readonly ProfileService _profile = new();

    internal Texture2D? TrainerSpriteOf(string id) => _assets.ImageFor("trainers", id);

    private void TrainerModal(string tab = "profile", string message = "")
    {
        Page("训练家中心", "TRAINER CARD     /     账号注册 · 形象切换 · 羁绊档案", "返回大厅", () => Lobby());
        ActionButton("我的名片 / 形象", 50, 88, 190, () => TrainerModal("profile"), tab == "profile", 40);
        ActionButton("账号登录 / 注册", 252, 88, 190, () => TrainerModal("auth"), tab == "auth", 40);
        ActionButton("排位排行榜", 454, 88, 170, () => TrainerModal("rank"), tab == "rank", 40);

        if (tab == "auth")
        {
            BuildAuthTab(message);
            return;
        }
        if (tab == "rank")
        {
            BuildLeaderboardTab(message);
            return;
        }

        // Profile & 53 curated trainer sprites picker
        PanelAt(50, 144, 370, 520);
        PanelAt(436, 144, 794, 520);

        string currentSprite = _profile.TrainerSprite;
        Picture(TrainerSpriteOf(currentSprite), 75, 166, 118, 118);
        Caption(_profile.DisplayName, 206, 172, 196, 22, Colors.White);
        Caption(TrainerCatalog.NameOf(currentSprite), 206, 208, 196, 15, ChampionsTheme.Cyan);
        Caption($"{_profile.RankTier}  ·  {_profile.Rating} 分", 206, 236, 196, 16, ChampionsTheme.RankColor(_profile.RankTier));
        Caption(_profile.IsLoggedIn ? $"云端账号：{_profile.Username}" : "当前为本地训练家档案", 74, 294, 320, 14, _profile.IsLoggedIn ? ChampionsTheme.Green : ChampionsTheme.TextMuted);

        Caption("训练家昵称", 74, 324, 200, 14, ChampionsTheme.TextMuted);
        var nickInput = Place(new LineEdit { Text = _profile.DisplayName, MaxLength = 16, PlaceholderText = "输入训练家昵称" }, 74, 352, 220, 36);
        var status = Caption(message, 74, 404, 325, 14, ChampionsTheme.Gold);

        ActionButton("保存昵称", 304, 352, 92, async () =>
        {
            var res = await _profile.UpdateTrainerAsync(_address, nickInput.Text, currentSprite);
            CallDeferred(nameof(RefreshTrainerProfile), res.Message);
        }, true, 36);

        Caption("羁绊最高的宝可梦", 74, 438, 280, 15, Colors.White);
        var topBonds = _profile.ActiveBonds.OrderByDescending(p => p.Value.Friendship).ThenByDescending(p => p.Value.Battles).Take(4).ToArray();
        if (topBonds.Length == 0)
        {
            Caption("尚无并肩作战记录，去对战培养亲密度吧！", 74, 472, 320, 13, ChampionsTheme.TextMuted);
        }
        else
        {
            for (int i = 0; i < topBonds.Length; i++)
            {
                var (spId, bond) = topBonds[i];
                int y = 472 + i * 44;
                Picture(_assets.ImageFor("icons", spId), 70, y, 36, 32);
                string spZh = _data.Zh.SpeciesName(spId);
                Caption($"{spZh}   ♥ {bond.Friendship}/255   ({bond.BondTitle})", 112, y, 280, 13, ChampionsTheme.BondColor(bond.BondLevel));
                var bar = Place(new ColorRect { Color = new("243b55") }, 112, y + 26, 260, 6);
                Place(new ColorRect { Color = ChampionsTheme.BondColor(bond.BondLevel) }, 112, y + 26, (int)(260f * bond.Friendship / 255f), 6);
                _ = bar;
            }
        }

        // Right side: 53 Curated Trainers Grid
        Caption("选择训练家形象（53 位历代训练家像素立绘）", 458, 160, 500, 17, Colors.White);
        var scroll = Place(new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }, 456, 198, 754, 446);
        var grid = new GridContainer { Columns = 6 };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        scroll.AddChild(grid);
        foreach (var opt in TrainerCatalog.All)
        {
            string sid = opt.Id;
            var btn = new Button
            {
                CustomMinimumSize = new(115, 92),
                Text = opt.Name,
                FocusMode = Control.FocusModeEnum.None,
                Icon = TrainerSpriteOf(sid),
                IconAlignment = HorizontalAlignment.Center,
                VerticalIconAlignment = VerticalAlignment.Top,
                ExpandIcon = true,
                ClipText = true
            };
            bool active = sid == currentSprite;
            btn.AddThemeStyleboxOverride("normal", ChampionsTheme.Card(active ? new("1b4b5c") : ChampionsTheme.CardAltBg, active ? ChampionsTheme.Cyan : ChampionsTheme.CardBorder, 10, active ? 2 : 1));
            btn.AddThemeStyleboxOverride("hover", ChampionsTheme.Card(new("274f6e"), ChampionsTheme.CyanHover, 10, 1));
            btn.AddThemeFontSizeOverride("font_size", 12);
            btn.Pressed += async () =>
            {
                var res = await _profile.UpdateTrainerAsync(_address, nickInput.Text, sid);
                CallDeferred(nameof(RefreshTrainerProfile), res.Message);
            };
            grid.AddChild(btn);
        }
        _ = status;
    }

    private void RefreshTrainerProfile(string msg) => TrainerModal("profile", msg);
    private void RefreshTrainerAuth(string msg) => TrainerModal("auth", msg);

    private void BuildAuthTab(string message)
    {
        PanelAt(50, 144, 560, 490);
        PanelAt(630, 144, 600, 490);

        Caption(_profile.IsLoggedIn ? "当前已登录云端训练家" : "登录 / 注册训练家账号", 78, 166, 480, 21, Colors.White);
        Caption($"服务器：{_address}", 78, 202, 500, 14, ChampionsTheme.Cyan);

        if (_profile.IsLoggedIn)
        {
            Picture(TrainerSpriteOf(_profile.TrainerSprite), 78, 248, 128, 128);
            Caption(_profile.DisplayName, 224, 256, 350, 26, Colors.White);
            Caption($"账号：{_profile.Username}", 224, 296, 350, 16, ChampionsTheme.TextMuted);
            Caption($"段位：{_profile.RankTier}  ·  {_profile.Rating} 分  ·  {_profile.Wins} 胜 / {_profile.Losses} 负", 224, 330, 360, 16, ChampionsTheme.Gold);
            ActionButton("退出云端登录", 78, 420, 210, () => { _profile.Logout(); TrainerModal("auth", "已退出登录，切换回本地档案"); }, false, 44);
        }
        else
        {
            Caption("用户名（2–20 位字母/数字/下划线）", 78, 242, 420, 14, ChampionsTheme.TextMuted);
            var userIn = Place(new LineEdit { PlaceholderText = "例如：red_champ" }, 78, 272, 490, 40);
            Caption("密码（至少 4 位）", 78, 326, 420, 14, ChampionsTheme.TextMuted);
            var passIn = Place(new LineEdit { PlaceholderText = "请输入密码", Secret = true }, 78, 356, 490, 40);
            Caption("训练家昵称（仅注册时生效）", 78, 410, 420, 14, ChampionsTheme.TextMuted);
            var nickIn = Place(new LineEdit { Text = _profile.DisplayName, MaxLength = 16, PlaceholderText = "显示在名片与选队界面的中文昵称" }, 78, 440, 490, 40);
            ActionButton("登录", 78, 502, 236, async () =>
            {
                var res = await _profile.LoginAsync(_address, userIn.Text, passIn.Text);
                CallDeferred(nameof(RefreshTrainerAuth), res.Message);
            }, true, 46);
            ActionButton("注册新训练家", 332, 502, 236, async () =>
            {
                var res = await _profile.RegisterAsync(_address, userIn.Text, passIn.Text, nickIn.Text, _profile.TrainerSprite);
                CallDeferred(nameof(RefreshTrainerAuth), res.Message);
            }, false, 46);
        }

        Caption(message, 78, 570, 500, 15, ChampionsTheme.Gold);

        Caption("账号与亲密度说明", 658, 166, 480, 21, Colors.White);
        string[] notes =
        [
            "• 注册完全轻量：仅需用户名与密码，服务端采用加盐 PBKDF2-SHA256 存储。",
            "• 不注册也可以游客身份进行单机、休闲与私人房间对战。",
            "• 登录后，每场对战结束会自动保存与每只出战宝可梦的亲密度：",
            "    - 初始亲密度 70 / 上限 255",
            "    - 胜利 +12 · 失利 +6",
            "    - 5 档羁绊称号：初识 / 默契 / 信赖 / 挚友 / 灵魂搭档",
            "• 真实影响技能：报恩 / 迁怒威力随亲密度实时计算！",
            "• 排位模式强制关闭好感度挺住效果，保证公平竞技；",
            "  休闲自定义房可开启 Lv.5 灵魂搭档 5% 挺住彩蛋。"
        ];
        for (int i = 0; i < notes.Length; i++)
            Caption(notes[i], 658, 222 + i * 38, 540, 15, i % 3 == 0 ? ChampionsTheme.TextPrimary : ChampionsTheme.TextMuted);
    }

    private void BuildLeaderboardTab(string message)
    {
        PanelAt(50, 144, 1180, 510);
        Caption("排位天梯排行榜（按 Elo 积分降序）", 78, 162, 520, 20, Colors.White);
        var info = Caption(message == "" ? "正在从服务器读取排行榜…" : message, 78, 202, 1120, 14, ChampionsTheme.Gold);
        var box = Place(new VBoxContainer(), 78, 238, 1120, 390);
        box.AddThemeConstantOverride("separation", 6);
        _ = TaskSafeLoadLeaderboard(box, info);
    }

    private async System.Threading.Tasks.Task TaskSafeLoadLeaderboard(VBoxContainer box, Label info)
    {
        var (entries, err) = await _profile.FetchLeaderboardAsync(_address);
        CallDeferred(nameof(FillLeaderboard), box, info, err, System.Text.Json.JsonSerializer.Serialize(entries));
    }

    private void FillLeaderboard(VBoxContainer box, Label info, string err, string json)
    {
        if (!IsInstanceValid(box)) return;
        if (!string.IsNullOrEmpty(err)) { info.Text = err; return; }
        var entries = System.Text.Json.JsonSerializer.Deserialize<TrainerSummary[]>(json) ?? [];
        if (entries.Length == 0) { info.Text = "暂无注册训练家上榜，快来抢占榜首！"; return; }
        info.Text = $"共 {entries.Length} 名训练家上榜";
        for (int i = 0; i < Math.Min(10, entries.Length); i++)
        {
            var e = entries[i];
            var row = new Panel { CustomMinimumSize = new(1100, 34) };
            row.AddThemeStyleboxOverride("panel", ChampionsTheme.Card(i == 0 ? ChampionsTheme.GoldDark : ChampionsTheme.CardAltBg, i < 3 ? ChampionsTheme.Gold : ChampionsTheme.CardBorder, 8, 1));
            var label = new Label
            {
                Text = $"  #{i + 1,-3}  {e.DisplayName,-14}   [{TrainerCatalog.NameOf(e.TrainerSprite)}]      {e.RankTier}  ·  {e.Rating} 分      战绩 {e.Wins} 胜 / {e.Losses} 负",
                Position = new(10, 5),
                Size = new(1080, 24)
            };
            label.AddThemeFontSizeOverride("font_size", 15);
            label.AddThemeColorOverride("font_color", i == 0 ? ChampionsTheme.Gold : Colors.White);
            row.AddChild(label);
            box.AddChild(row);
        }
    }
}
