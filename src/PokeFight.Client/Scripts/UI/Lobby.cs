using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Formulas;
using PokeFight.Core.Net;
using PokeFight.Core.Profiles;
using PokeFight.Core.Teams;
using File = System.IO.File;

namespace PokeFight.Client;

public partial class Main
{
    private static readonly Color Aqua = ChampionsTheme.Cyan, Soft = ChampionsTheme.TextMuted, Yellow = ChampionsTheme.Gold;
    internal static readonly string[] Skies = ["晴朗", "大晴天", "下雨", "沙暴", "下雪", "大日照", "大雨", "乱流"];
    internal static readonly string[] Grounds = ["普通场地", "电气场地", "青草场地", "薄雾场地", "精神场地"];
    private Control? _page;
    private Theme _theme = null!;
    private Showdown _codec = null!;
    private TeamSet[] _roster = [];
    private string _address = "ws://127.0.0.1:3000/ws", _code = "";
    private RoomRules _rules = new();
    private readonly TrainerItem[] _onlineBag = [TrainerItem.FullRestore, TrainerItem.FullHeal, TrainerItem.Revive];
    private readonly AudioStreamPlayer _music = new() { VolumeDb = -17 }, _cry = new() { VolumeDb = -10 };
    private bool _muted;
    private string _serverStatus = "";
    private Color _serverStatusTint = ChampionsTheme.TextMuted;
    private System.Diagnostics.Process? _localServerProc;
    private Label? _serverStatusLabel;
    private static string TeamFile => ProjectSettings.GlobalizePath("user://team.txt");

    private void InitLobby()
    {
        AddChild(_music); AddChild(_cry);
        _theme = new Theme { DefaultFont = new SystemFont { FontNames = ["Microsoft YaHei UI", "Noto Sans CJK SC", "PingFang SC", "Arial"] }, DefaultFontSize = 16 };
        _codec = new(_data);
        _roster = _codec.Import(Showdown.Starter);
        var args = OS.GetCmdlineUserArgs();
        if (Array.IndexOf(args, "--online-test") >= 0) { InitOnlineCheck(args); return; }
        bool isAutoTest = args.Any(a => a.EndsWith("-test", StringComparison.Ordinal));
        try
        {
            if (File.Exists(TeamFile))
            {
                _roster = _codec.Import(File.ReadAllText(TeamFile));
                if (!isAutoTest)
                {
                    UseCustomTeam = true;
                    ResetBattle();
                }
            }
        }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException) { GD.PushWarning(e.Message); }
        if (Array.IndexOf(args, "--lobby") >= 0) Lobby();
    }

    private void UpdateServerStatusUi(string text, bool ok)
    {
        _serverStatus = text;
        _serverStatusTint = ok ? ChampionsTheme.Green : ChampionsTheme.Crimson;
        if (_serverStatusLabel != null && IsInstanceValid(_serverStatusLabel))
        {
            _serverStatusLabel.Text = text;
            _serverStatusLabel.AddThemeColorOverride("font_color", _serverStatusTint);
        }
    }

    private async System.Threading.Tasks.Task CheckServerHealthAsync()
    {
        _address = NormalizeServerAddress(_address);
        string baseUrl = ProfileService.HttpBaseFromWs(_address);
        try
        {
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            string json = await http.GetStringAsync(baseUrl + "/health");
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            int udp = doc.RootElement.TryGetProperty("udpPort", out var p) ? p.GetInt32() : 3200;
            int pubUdp = doc.RootElement.TryGetProperty("publicUdpPort", out var pp) ? pp.GetInt32() : 0;
            string udpInfo = pubUdp > 0 && pubUdp != udp ? $"UDP:{udp}→{pubUdp}" : $"UDP:{udp}";
            CallDeferred(nameof(ApplyServerHealthResult), $"● 在线 ({udpInfo})", true);
        }
        catch (Exception)
        {
            CallDeferred(nameof(ApplyServerHealthResult), "● 未连接（请启动服务器）", false);
        }
    }

    private void ApplyServerHealthResult(string text, bool ok) => UpdateServerStatusUi(text, ok);

    private void StartLocalServer()
    {
        if (_localServerProc is { HasExited: false })
        {
            UpdateServerStatusUi("● 本机服已运行，正在检测…", true);
            _ = CheckServerHealthAsync();
            return;
        }
        string root = ResolveContentRoot();
        string bundledExe = Path.Combine(root, "server", "PokeFight.Server.exe");
        string bundledDll = Path.Combine(root, "server", "PokeFight.Server.dll");
        string devReleaseDll = Path.Combine(root, "src", "PokeFight.Server", "bin", "Release", "net10.0", "PokeFight.Server.dll");
        string devDebugDll = Path.Combine(root, "src", "PokeFight.Server", "bin", "Debug", "net10.0", "PokeFight.Server.dll");
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo { UseShellExecute = false, CreateNoWindow = true };
            if (File.Exists(bundledExe))
            {
                psi.FileName = bundledExe;
                psi.WorkingDirectory = Path.GetDirectoryName(bundledExe)!;
                psi.Arguments = "--urls http://0.0.0.0:3000 --UdpAddress 0.0.0.0 --UdpPort 3200 --PublicUdpPort 11193";
            }
            else if (File.Exists(bundledDll) || File.Exists(devReleaseDll) || File.Exists(devDebugDll))
            {
                string dll = File.Exists(bundledDll) ? bundledDll : File.Exists(devReleaseDll) ? devReleaseDll : devDebugDll;
                psi.FileName = "dotnet";
                psi.WorkingDirectory = Path.GetDirectoryName(dll)!;
                psi.Arguments = $"\"{dll}\" --urls http://0.0.0.0:3000 --UdpAddress 0.0.0.0 --UdpPort 3200 --PublicUdpPort 11193";
            }
            else
            {
                UpdateServerStatusUi("● 未找到服务端程序", false);
                return;
            }
            _localServerProc = System.Diagnostics.Process.Start(psi);
            _address = "ws://127.0.0.1:3000/ws";
            UpdateServerStatusUi("● 正在启动本机服…", true);
            _ = System.Threading.Tasks.Task.Run(async () =>
            {
                await System.Threading.Tasks.Task.Delay(1800);
                await CheckServerHealthAsync();
            });
        }
        catch (Exception e)
        {
            UpdateServerStatusUi($"● 启动失败：{e.Message}", false);
        }
    }

    private void ToggleSound()
    {
        _muted = !_muted;
        _music.StreamPaused = _muted;
        if (_muted) { _cry.Stop(); _sounds.Stop(); }
    }
    private void Cry(int side)
    {
        if (_muted) return;
        _cry.Stream = _assets.AudioFor("cries", World.Units[side].Build.Species.Id);
        if (_cry.Stream != null && DisplayServer.GetName() != "headless") _cry.Play();
    }

    private T Place<T>(T node, int x, int y, int w, int h) where T : Control
    {
        _page!.AddChild(node);
        node.Position = new(x, y); node.Size = new(w, h);
        return node;
    }
    private static StyleBoxFlat Tile(Color color, int radius = 9) => ChampionsTheme.Pill(color, radius);
    private void PanelAt(int x, int y, int w, int h) =>
        Place(new Panel(), x, y, w, h).AddThemeStyleboxOverride("panel", ChampionsTheme.Card(ChampionsTheme.CardBg, ChampionsTheme.CardBorder, 14, 1));
    private Label Caption(string text, int x, int y, int width, int size = 16, Color? tint = null, bool center = false)
    {
        var label = Place(new Label
        {
            Text = text,
            ClipText = true,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left
        }, x, y, width, size + 14);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", tint ?? Soft);
        return label;
    }
    private Button ActionButton(string text, int x, int y, int width, Action action, bool primary = false, int height = 44)
    {
        var button = Place(new Button { Text = text, FocusMode = Control.FocusModeEnum.None, ClipText = true }, x, y, width, height);
        button.AddThemeStyleboxOverride("normal", ChampionsTheme.Card(primary ? Aqua : new("203a56"), primary ? Aqua.Lightened(.25f) : ChampionsTheme.CardBorder, 10, 1));
        button.AddThemeStyleboxOverride("hover", ChampionsTheme.Card(primary ? ChampionsTheme.CyanHover : new("2e5275"), ChampionsTheme.Cyan, 10, 1));
        button.AddThemeStyleboxOverride("pressed", ChampionsTheme.Card(new("146a73"), ChampionsTheme.Cyan, 10, 1));
        if (primary) foreach (string state in new[] { "font_color", "font_hover_color" }) button.AddThemeColorOverride(state, new("072030"));
        button.Pressed += action;
        return button;
    }
    private OptionButton SelectBox(IEnumerable<string> entries, int selected, int x, int y, int width, Action<int>? change = null)
    {
        var box = Place(new OptionButton { FitToLongestItem = false, ClipText = true }, x, y, width, 36);
        foreach (string name in entries) box.AddItem(name);
        box.Select(Math.Clamp(selected, 0, Math.Max(0, box.ItemCount - 1)));
        if (change != null) box.ItemSelected += i => change((int)i);
        return box;
    }
    private void Picture(Texture2D? texture, int x, int y, int w, int h)
    {
        if (texture == null) return;
        Place(new TextureRect
        {
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            MouseFilter = Control.MouseFilterEnum.Ignore
        }, x, y, w, h);
    }
    private void ClosePage()
    {
        _page?.Hide(); _page?.QueueFree(); _page = null;
        _hud.Visible = true;
    }
    private void Page(string title, string subtitle, string back, Action exit)
    {
        ClosePage(); _hud.Visible = false;
        _page = new Control { Size = new(1280, 720), Theme = _theme };
        GetNode<CanvasLayer>("HUD").AddChild(_page);
        Place(new ColorRect { Color = ChampionsTheme.StadiumBg }, 0, 0, 1280, 720);
        // Header strip (Pokémon Champions broadcast style)
        Place(new Panel(), 0, 0, 1280, 74).AddThemeStyleboxOverride("panel", ChampionsTheme.Card(ChampionsTheme.HeaderBg, ChampionsTheme.CardBorder, 0, 1));
        Place(new ColorRect { Color = Aqua }, 0, 72, 1280, 2);
        Caption(title, 50, 16, 260, 28, Colors.White);
        Caption(subtitle, 300, 24, 680, 14, Aqua);
        ActionButton(back, 1068, 17, 162, exit, false, 40);
        if (_music.Stream == null && _assets.AudioFor("bgm", "bw-trainer") is { } song)
        {
            song.Loop = true; _music.Stream = song;
            if (DisplayServer.GetName() != "headless") _music.Play();
            _music.StreamPaused = _muted;
        }
    }
    internal Texture2D? TrainerIcon(TrainerItem item) => _assets.ImageFor("trainerItems", item.ToString().ToLowerInvariant());
    private Texture2D PortraitOf(string id) => _assets.GetSpriteFrames(_data.Species[id].BaseSpecies, id, false, false, AnimState.Idle).Frames[0];

    private static readonly string[] ModeLabels = ["竞技 · 四选二", "大乱斗 · 全开", "竞技 · 四选一", "仅 Mega", "仅太晶", "仅 Z 招式", "仅极巨化", "全部禁用"];
    private static readonly GimmickRuleSet?[] Modes = [null, GimmickRuleSet.FreeForAll, new(1), new(1, Gimmick.Mega), new(1, Gimmick.Terastallize), new(1, Gimmick.ZMove), new(1, Gimmick.Dynamax), new(1, Gimmick.None)];

    private void Lobby(string message = "")
    {
        bool isDoubles = _rules.Count == 4 || _rules.FourPlayers;
        var pointEval = TierPoints.EvaluateTeam(_data, _roster, isDoubles);
        Page("POKEFIGHT", "CHAMPIONS ARENA   /   即时竞技对战大厅   ·   Lv. 50", "单机选队", () => { ClosePage(); _music.Stop(); _music.Stream = null; ResetBattle(); });

        // Top Header Utility Buttons & Trainer Badge
        ActionButton("排行榜", 698, 17, 94, () => TrainerModal("rank"), false, 40);
        ActionButton("录像", 802, 17, 82, ReplayList, false, 40);
        Button? mute = null;
        string SoundLabel() => _muted ? "开音" : "静音";
        mute = ActionButton(SoundLabel(), 894, 17, 74, () => { ToggleSound(); mute!.Text = SoundLabel(); }, false, 40);
        ActionButton("训练家", 978, 17, 80, () => TrainerModal("profile"), false, 40);

        // Trainer Mini Card Row + Compact Server Control Strip
        PanelAt(50, 84, 1180, 72);
        Picture(TrainerSpriteOf(_profile.TrainerSprite), 62, 92, 54, 54);
        Caption($"{_profile.DisplayName}  ·  {TrainerCatalog.NameOf(_profile.TrainerSprite)}", 124, 92, 260, 18, Colors.White);
        var rankTint = ChampionsTheme.RankColor(_profile.RankTier);
        Caption($"{_profile.RankTier} · {_profile.Rating}分  |  " + (_profile.IsLoggedIn ? $"云端 {_profile.Username}" : "本地档案"), 124, 122, 340, 12, _profile.IsLoggedIn ? ChampionsTheme.Green : rankTint);
        ActionButton(_profile.IsLoggedIn ? "名片" : "登录/注册", 464, 100, 102, () => TrainerModal(_profile.IsLoggedIn ? "profile" : "auth"), !_profile.IsLoggedIn, 38);
        ActionButton("编辑队伍 / 汉化", 574, 100, 146, () => Builder(0, returnToOffline: false), true, 38);

        // Server connection bar right inside the top card
        Caption("联机服务器", 734, 88, 90, 11, Soft);
        var addrEdit = Place(new LineEdit { Text = _address, PlaceholderText = "ws://服务器地址:55865/ws" }, 734, 108, 250, 34);
        addrEdit.TextChanged += t => _address = t.Trim();
        _serverStatusLabel = Caption(_serverStatus == "" ? "● 点「检测」或「启动本机服」" : _serverStatus, 824, 88, 220, 11, _serverStatus == "" ? Soft : _serverStatusTint);
        ActionButton("检测", 992, 108, 66, () => { _address = NormalizeServerAddress(addrEdit.Text); addrEdit.Text = _address; _ = CheckServerHealthAsync(); }, false, 34);
        ActionButton("启动本机服", 1066, 108, 148, () => StartLocalServer(), false, 34);

        // === Main 3-Column Pokémon Champions Mode Cards ===
        // 1. Ranked Card
        Place(new Panel(), 50, 166, 360, 264).AddThemeStyleboxOverride("panel", ChampionsTheme.Card(ChampionsTheme.CardBg, ChampionsTheme.Gold, 14, 2));
        Place(new ColorRect { Color = ChampionsTheme.Gold }, 50, 166, 360, 4);
        Caption("🏆 排位对战", 72, 182, 220, 22, ChampionsTheme.Gold);
        Caption($"RANKED  ·  限总分 ≤ {pointEval.Budget}", 72, 214, 260, 13, Soft);
        string budgetState = pointEval.IsLegal ? $"当前队伍 {pointEval.TotalPoints}/{pointEval.Budget} 分 · 排位合法" : $"当前队伍 {pointEval.TotalPoints}/{pointEval.Budget} 分 · 超出上限!";
        Place(new Panel(), 72, 246, 316, 42).AddThemeStyleboxOverride("panel", ChampionsTheme.Card(ChampionsTheme.CardAltBg, pointEval.IsLegal ? ChampionsTheme.Green : ChampionsTheme.Crimson, 9, 1));
        Caption(budgetState, 82, 254, 296, 14, pointEval.IsLegal ? ChampionsTheme.Green : ChampionsTheme.Crimson, true);
        SelectBox(["排位单打 · 6选3", "排位双打 · 6选4"], _rules.Count == 4 ? 1 : 0, 72, 302, 316, i => { _rules = _rules with { Count = i == 0 ? 3 : 4, FourPlayers = false }; Lobby(); });
        Caption("无训练家背包 · 关闭好感度挺住 · Elo 同阶匹配", 72, 344, 316, 12, Soft, true);
        ActionButton("开始排位匹配", 72, 372, 316, () => ConnectRoom("ranked"), true, 46);

        // 2. Casual Card
        Place(new Panel(), 428, 166, 360, 264).AddThemeStyleboxOverride("panel", ChampionsTheme.Card(ChampionsTheme.CardBg, ChampionsTheme.Cyan, 14, 1));
        Place(new ColorRect { Color = ChampionsTheme.Cyan }, 428, 166, 360, 4);
        Caption("⚡ 休闲对战", 450, 182, 220, 22, ChampionsTheme.Cyan);
        Caption("CASUAL  ·  无分级分值限制", 450, 214, 280, 13, Soft);
        Caption("支持 UDP 优先 + WS 自动回退（防火墙也能连）", 450, 248, 316, 12, ChampionsTheme.Green);
        Caption("选择匹配赛制", 450, 280, 200, 12, Soft);
        SelectBox(["6 选 3 单打", "6 选 6 单打", "单人双打 6选4", "四人真 2v2"], _rules.FourPlayers ? 3 : _rules.Count == 4 ? 2 : _rules.Count == 3 ? 0 : 1, 450, 308, 316, i => { _rules = _rules with { Count = i == 0 ? 3 : i == 1 ? 6 : 4, FourPlayers = i == 3 }; Lobby(); });
        ActionButton("快速匹配 · 标准道馆", 450, 372, 316, () => ConnectRoom("quick"), true, 46);

        // 3. Private Room Card
        Place(new Panel(), 806, 166, 424, 264).AddThemeStyleboxOverride("panel", ChampionsTheme.Card(ChampionsTheme.CardBg, ChampionsTheme.CardBorder, 14, 1));
        Place(new ColorRect { Color = new("7da8ff") }, 806, 166, 424, 4);
        Caption("🏟 私人房间", 828, 182, 200, 22, Colors.White);
        Place(new LineEdit { Text = _code, MaxLength = 6, PlaceholderText = "六位房间码" }, 1006, 182, 108, 34).TextChanged += t => _code = t.Trim();
        ActionButton("加入", 1122, 182, 86, () => ConnectRoom("join"), false, 34);
        SelectBox(ArenaStage.Names, (int)_rules.Map, 828, 226, 184, i => _rules = _rules with { Map = (ArenaId)i });
        SelectBox(ArenaStage.Times, (int)_rules.Lighting, 1022, 226, 186, i => _rules = _rules with { Night = i == 1, Time = i == 1 ? DayPhase.Noon : (DayPhase)i });
        SelectBox(Skies, (int)_rules.Weather, 828, 268, 122, i => _rules = _rules with { Weather = (Weather)i });
        SelectBox(Grounds, (int)_rules.Terrain, 956, 268, 122, i => _rules = _rules with { Terrain = (Terrain)i });
        SelectBox(Enumerable.Range(1, 5).Select(i => $"耐久×{i}"), _rules.Durability / 100 - 1, 1084, 268, 124, i => _rules = _rules with { Durability = (i + 1) * 100 });
        SelectBox(["允许背包", "禁用背包"], _rules.Items ? 0 : 1, 828, 310, 118, i => _rules = _rules with { Items = i == 0 });
        SelectBox(ModeLabels, Array.IndexOf(Modes, _rules.Gimmicks), 952, 310, 146, i => _rules = _rules with { Gimmicks = Modes[i] });
        SelectBox(["挺住关", "挺住开"], _rules.AllowAffection ? 1 : 0, 1104, 310, 104, i => _rules = _rules with { AllowAffection = i == 1 });
        for (int i = 0; i < 3; i++)
        {
            int slot = i;
            var bag = SelectBox(Pool.Select(BattleHud.Label), (int)_onlineBag[i], 828 + i * 128, 350, 122, n => _onlineBag[slot] = Pool[n]);
            for (int index = 1; index < Pool.Length; index++)
                if (TrainerIcon(Pool[index]) is { } icon) bag.SetItemIcon(index, icon);
        }
        ActionButton("创建私人房间", 828, 390, 380, () => ConnectRoom("create"), false, 34);

        // === Bottom 6-Slot Active Roster Strip ===
        PanelAt(50, 444, 1180, 214);
        Caption("出战阵容（点击任意成员直接编辑）", 74, 456, 360, 17, Colors.White);
        Caption($"总携带分：{pointEval.TotalPoints} / {pointEval.Budget}（{(isDoubles ? "双打分级" : "单打分级")}）", 840, 456, 370, 14, pointEval.IsLegal ? Aqua : ChampionsTheme.Crimson);
        for (int i = 0; i < 6; i++)
        {
            int idx = i;
            int x = 72 + i * 190;
            var set = _roster[i];
            var sp = _data.Species[set.Species];
            var mp = pointEval.Members[i];
            var bond = _profile.GetBond(sp.Id);
            Place(new Panel(), x, 488, 178, 154).AddThemeStyleboxOverride("panel", ChampionsTheme.Card(ChampionsTheme.CardAltBg, ChampionsTheme.CardBorder, 10, 1));
            Picture(PortraitOf(set.Species), x + 30, 492, 112, 86);
            Picture(_assets.ImageFor("items", set.Item), x + 138, 548, 28, 28);
            Caption(_data.Zh.SpeciesName(sp.Id, sp.Name), x + 6, 574, 166, 15, Colors.White, true);
            Caption($"{mp.EffectiveTier} · {mp.Points}分{(mp.MegaAdjusted ? "M" : "")}", x + 6, 598, 92, 11, ChampionsTheme.TierColor(mp.EffectiveTier));
            Caption($"♥ Lv.{bond.BondLevel}", x + 98, 598, 72, 11, ChampionsTheme.BondColor(bond.BondLevel));
            var hit = Place(new Button { Flat = true, FocusMode = Control.FocusModeEnum.None }, x, 488, 178, 154);
            hit.Pressed += () => Builder(idx);
        }

        Caption(message == "" ? "提示：排位模式限定总携带分 ≤ 20（Mega 形态按较高分级计分）；并肩战斗会自动提升亲密度。" : message, 54, 672, 1170, 15, message == "" ? Soft : Yellow);
        GD.Print($"Lobby · icon={_assets.ImageFor("icons", "absol") != null} held={_assets.ImageFor("items", "lifeorb") != null} music={_music.Stream != null}");
    }

    private static string Summary(RoomRules r)
    {
        var rules = r.Gimmicks ?? new();
        string label = rules.AllowedGimmicks switch
        {
            Gimmick.None => "禁用变身",
            Gimmick.Mega => "仅 Mega",
            Gimmick.Terastallize => "仅太晶",
            Gimmick.ZMove => "仅 Z 招式",
            Gimmick.Dynamax => "仅极巨化",
            _ => rules.MaxGimmicksPerPlayer switch { 1 => "四选一", 4 => "大乱斗", _ => "四选二" }
        };
        string mode = r.Ranked ? "排位" : r.FourPlayers ? "2v2" : r.Count == 4 ? "单人双打" : "单打";
        return $"{mode} 6选{r.Count}  ·  {ArenaStage.Names[(int)r.Map]}  ·  {ArenaStage.Times[(int)r.Lighting]}  ·  {Skies[(int)r.Weather]}  ·  {Grounds[(int)r.Terrain]}  ·  {(r.Items ? "背包" : "禁背包")}  ·  耐久×{r.Durability / 100}  ·  {label}";
    }
    private void Waiting(Notice notice)
    {
        Page(notice.Rules?.Ranked == true ? "排位匹配中" : notice.Code == null ? "快速匹配" : "私人房间", Summary(notice.Rules!), "取消并返回", () => LeaveOnline());
        PanelAt(280, 166, 720, 360);
        if (notice.Rules!.FourPlayers) Caption($"{((notice.Side & 1) == 0 ? "青队" : "红队")}    ·    还需 {notice.Remaining} 人    /    前两位同队，后两位同队", 300, 465, 680, 17, Yellow, true);
        Caption(notice.Rules.Ranked ? "正在匹配段位相近的训练家…" : notice.Code == null ? "正在寻找同赛制的对手" : "分享此房间码给其他玩家", 300, 216, 680, 22, Soft, true);
        Caption(notice.Code ?? "匹配中…", 300, 287, 680, 52, Aqua, true);
        if (notice.Code != null) ActionButton("复制房间码", 510, 404, 260, () => DisplayServer.ClipboardSet(notice.Code), true);
    }

    private readonly List<int> _order = [];
    private Label _clock = null!, _ready = null!, _details = null!;
    private readonly Button[] _cards = new Button[6];
    private Button _lock = null!;
    private bool _selecting, _confirmed;
    private int _count;
    private void TeamSelect(Notice n)
    {
        Page("选择出战顺序", Summary(n.Rules!), "退出房间", () => LeaveOnline());
        _selecting = true; _confirmed = false; _order.Clear(); _count = n.Rules!.Picks;
        PanelAt(50, 96, 1180, 222); PanelAt(50, 336, 1180, 326);
        _ready = Caption("其余玩家正在选队", 78, 108, 450, 17, Soft);
        if (OnlineTrainers is { Length: >= 2 })
        {
            var opp = OnlineTrainers[(n.Side & 1) ^ 1];
            Picture(TrainerSpriteOf(opp.TrainerSprite), 640, 100, 42, 42);
            Caption($"对手：{opp.DisplayName} · {opp.RankTier}({opp.Rating})", 688, 108, 280, 14, ChampionsTheme.Crimson);
        }
        _clock = Caption("", 980, 108, 220, 20, Yellow, true);
        if (n.Rules.FourPlayers) Caption("搭档的候选阵容", 650, 348, 480, 18, Soft);
        Caption(n.Rules.FourPlayers ? "我的阵容   /   三选二，第一位首发" : _count == 4 ? "我的阵容   /   前两位首发，后两位分别替补" : "我的阵容    /    第一位将首发", 78, 348, 600, 18, Aqua);
        for (int i = 0; i < 6; i++)
        {
            int slot = i, x = 73 + i * 190;
            string rival = n.Opponent![i], mine = i >= 3 && n.Ally != null ? n.Ally[i - 3] : _roster[i].Species;
            Picture(PortraitOf(rival), x + 22, 146, 125, 104);
            Caption(_data.Zh.SpeciesName(rival), x, 260, 174, 16, Soft, true);
            Picture(PortraitOf(mine), x + 22, 386, 125, 98);
            if (n.Rules.FourPlayers && i >= 3) { Caption(_data.Zh.SpeciesName(mine), x, 496, 170, 16, Soft, true); continue; }
            Picture(_assets.ImageFor("items", _roster[i].Item), x + 134, 451, 32, 32);
            _cards[i] = ActionButton("", x, 492, 170, () => PickOnline(slot));
            _cards[i].MouseEntered += () => Describe(slot);
        }
        _details = Caption("", 77, 566, 825, 15, Soft);
        Caption(n.Rules.FourPlayers ? "1–3 选队   ·   再次点击撤回   ·   超时自动补齐" : "1–6 选队   ·   再次点击撤回   ·   超时自动补齐", 77, 604, 830, 14);
        _lock = ActionButton("", 921, 574, 279, ConfirmOnline, true, 52);
        UpdateChoices(); Describe(0); Clock(n);
    }
    private void Describe(int i)
    {
        var set = _roster[i];
        string itemName = set.Item == "" ? "" : "  ·  " + _data.Zh.ItemName(set.Item, _data.Items[set.Item].Name);
        _details.Text = string.Join(" / ", set.Moves.Select(m => _data.Zh.MoveName(m, _data.Moves[m].Base.Name))) + (set.Gigantamax ? "  ·  超极巨" : "") + "  ·  太晶" + _data.Zh.TypeName(set.Tera) + itemName;
    }
    private void Clock(Notice n)
    {
        _ready.Text = n.Ready ? "其余玩家已锁定" : "其余玩家正在选队";
        _clock.Text = $"选队剩余    {(n.Remaining + 59) / 60} s";
    }
    private void PickOnline(int slot)
    {
        if (_confirmed || _count == 2 && slot >= 3) return;
        if (!_order.Remove(slot) && _order.Count < _count) _order.Add(slot);
        Describe(slot); UpdateChoices(); Send(new("pick", Picks: _order.ToArray()));
    }
    private void UpdateChoices()
    {
        for (int i = 0; i < 6; i++)
        {
            if (_count == 2 && i >= 3) break;
            int rank = _order.IndexOf(i) + 1;
            _cards[i].Text = (rank > 0 ? $"#{rank}  " : "") + _data.Zh.SpeciesName(_roster[i].Species);
            _cards[i].AddThemeStyleboxOverride("normal", ChampionsTheme.Card(rank == 1 ? new("8a6220") : rank > 0 ? new("13776f") : new("203a56"), rank == 1 ? Yellow : Aqua, 10, 1));
        }
        _lock.Disabled = _confirmed || _order.Count != _count;
        _lock.Text = _confirmed ? "已锁定，等待对方" : _order.Count == _count ? "确认出战   Enter" : $"已选   {_order.Count} / {_count}";
    }
    private void ConfirmOnline()
    {
        if (_confirmed || _order.Count != _count) return;
        _confirmed = true; UpdateChoices(); Send(new("pick", Picks: _order.ToArray(), Confirm: true));
    }
    private void MenuInput(InputEvent ev)
    {
        if (!_selecting || ev is not InputEventKey { Pressed: true, Echo: false } key) return;
        int index = Array.IndexOf(Picks, key.Keycode);
        if (index >= 0) PickOnline(index);
        else if (key.Keycode == Key.Enter) ConfirmOnline();
        else if (key.Keycode == Key.Backspace && _order.Count > 0) PickOnline(_order[^1]);
    }
}
