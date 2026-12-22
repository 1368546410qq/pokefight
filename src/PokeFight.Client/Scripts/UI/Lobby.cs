using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Combat;
using PokeFight.Core.Formulas;
using PokeFight.Core.Net;
using PokeFight.Core.Teams;
using File = System.IO.File;

namespace PokeFight.Client;

public partial class Main
{
    private static readonly Color Aqua = new("5ce6d4"), Soft = new("b7cddf"), Yellow = new("ffda78");
    internal static readonly string[] Skies = ["晴朗", "大晴天", "下雨", "沙暴", "下雪", "大日照", "大雨", "乱流"];
    internal static readonly string[] Grounds = ["普通场地", "电气场地", "青草场地", "薄雾场地", "精神场地"];
    private Control? _page;
    private Theme _theme = null!;
    private Showdown _codec = null!;
    private TeamSet[] _roster = [];
    private string _address = "ws://127.0.0.1:5000/ws", _code = "";
    private RoomRules _rules = new();
    private readonly TrainerItem[] _onlineBag = [TrainerItem.FullRestore, TrainerItem.FullHeal, TrainerItem.Revive];
    private readonly AudioStreamPlayer _music = new() { VolumeDb = -17 }, _cry = new() { VolumeDb = -10 };
    private bool _muted;
    private static string TeamFile => ProjectSettings.GlobalizePath("user://team.txt");

    private void InitLobby()
    {
        AddChild(_music); AddChild(_cry);
        _theme = new Theme { DefaultFont = new SystemFont { FontNames = ["Microsoft YaHei UI", "Noto Sans CJK SC", "PingFang SC", "Arial"] }, DefaultFontSize = 16 };
        _codec = new(_data);
        _roster = _codec.Import(Showdown.Starter);
        var args = OS.GetCmdlineUserArgs();
        if (Array.IndexOf(args, "--online-test") >= 0) { InitOnlineCheck(args); return; }
        try { if (File.Exists(TeamFile)) _roster = _codec.Import(File.ReadAllText(TeamFile)); }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException) { GD.PushWarning(e.Message); }
        if (Array.IndexOf(args, "--lobby") >= 0) Lobby();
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
    private static StyleBoxFlat Tile(Color color, int radius = 9)
    {
        var style = new StyleBoxFlat { BgColor = color };
        style.SetCornerRadiusAll(radius);
        style.SetContentMarginAll(6);
        return style;
    }
    private void PanelAt(int x, int y, int w, int h) => Place(new Panel(), x, y, w, h).AddThemeStyleboxOverride("panel", Tile(new("12283ef8"), 14));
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
        button.AddThemeStyleboxOverride("normal", Tile(primary ? Aqua : new("25435e")));
        button.AddThemeStyleboxOverride("hover", Tile(primary ? new("91f9e9") : new("386080")));
        button.AddThemeStyleboxOverride("pressed", Tile(new("146a73")));
        if (primary) foreach (string state in new[] { "font_color", "font_hover_color" }) button.AddThemeColorOverride(state, new("072537"));
        button.Pressed += action;
        return button;
    }
    private OptionButton SelectBox(IEnumerable<string> entries, int selected, int x, int y, int width, Action<int>? change = null)
    {
        var box = Place(new OptionButton { FitToLongestItem = false, ClipText = true }, x, y, width, 38);
        foreach (string name in entries) box.AddItem(name);
        box.Select(selected);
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
        Place(new ColorRect { Color = new("071828df") }, 0, 0, 1280, 720);
        Caption(title, 52, 27, 290, 32, Colors.White);
        Caption(subtitle, 345, 39, 650, 16, Aqua);
        ActionButton(back, 1048, 29, 182, exit);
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
        Page("联机大厅", "POKEFIGHT     /     单打与双打      ·      Lv. 50", "返回单机选队", () => { ClosePage(); _music.Stop(); _music.Stream = null; ResetBattle(); });
        ActionButton("对战录像", 845, 29, 173, ReplayList);
        PanelAt(50, 100, 1180, 222);
        Caption("出战队伍", 76, 117, 220, 20, Colors.White);
        ActionButton("编辑队伍   /   Showdown", 957, 113, 248, () => Builder(0), true, 38);
        for (int i = 0; i < 6; i++)
        {
            int x = 76 + i * 190; var set = _roster[i];
            Picture(PortraitOf(set.Species), x + 22, 157, 126, 104);
            Picture(_assets.ImageFor("items", set.Item), x + 130, 229, 32, 32);
            Caption(_data.Species[set.Species].Name, x, 264, 174, 17, Colors.White, true);
        }
        PanelAt(50, 342, 524, 312); PanelAt(595, 342, 635, 312);
        Caption("连接服务器", 76, 359, 300, 20, Colors.White);
        Place(new LineEdit { Text = _address, PlaceholderText = "ws://主机地址:5000/ws" }, 76, 406, 472, 40).TextChanged += t => _address = t.Trim();
        SelectBox(["6 选 3", "6 选 6", "单人双打", "四人 2v2"], _rules.FourPlayers ? 3 : _rules.Count == 4 ? 2 : _rules.Count == 3 ? 0 : 1, 76, 464, 157, i => _rules = _rules with { Count = i == 0 ? 3 : i == 1 ? 6 : 4, FourPlayers = i == 3 });
        ActionButton("快速匹配   ·   标准规则", 248, 462, 300, () => ConnectRoom("quick"), true);
        Caption("已有房间码？", 76, 528, 350);
        Place(new LineEdit { Text = _code, MaxLength = 6, PlaceholderText = "六位房间码" }, 76, 572, 223, 42).TextChanged += t => _code = t.Trim();
        ActionButton("加入私人房间", 312, 571, 236, () => ConnectRoom("join"));
        Caption("私人房间", 621, 359, 226, 20, Colors.White);
        Button? mute = null;
        string SoundLabel() => _muted ? "开启声音" : "静音";
        mute = ActionButton(SoundLabel(), 1092, 358, 111, () => { ToggleSound(); mute!.Text = SoundLabel(); }, false, 36);
        SelectBox(["允许背包", "禁用背包"], _rules.Items ? 0 : 1, 621, 407, 180, i => _rules = _rules with { Items = i == 0 });
        SelectBox(ArenaStage.Times, (int)_rules.Lighting, 815, 407, 150, i => _rules = _rules with { Night = i == 1, Time = i == 1 ? DayPhase.Noon : (DayPhase)i });
        SelectBox(Enumerable.Range(1, 5).Select(i => $"耐久  × {i}"), _rules.Durability / 100 - 1, 980, 407, 223, i => _rules = _rules with { Durability = (i + 1) * 100 });
        SelectBox(Skies, (int)_rules.Weather, 621, 465, 180, i => _rules = _rules with { Weather = (Weather)i });
        SelectBox(Grounds, (int)_rules.Terrain, 815, 465, 150, i => _rules = _rules with { Terrain = (Terrain)i });
        Caption("我的训练家背包    /    Z · X · C", 621, 528, 310);
        SelectBox(ModeLabels, Array.IndexOf(Modes, _rules.Gimmicks), 980, 520, 223, i => _rules = _rules with { Gimmicks = Modes[i] });
        SelectBox(ArenaStage.Names, (int)_rules.Map, 815, 357, 245, i => _rules = _rules with { Map = (ArenaId)i });
        ActionButton("创建私人房间", 980, 462, 223, () => ConnectRoom("create"), true);
        for (int i = 0; i < 3; i++)
        {
            int slot = i;
            var bag = SelectBox(Pool.Select(BattleHud.Label), (int)_onlineBag[i], 621 + i * 198, 574, 186, n => _onlineBag[slot] = Pool[n]);
            for (int index = 1; index < Pool.Length; index++)
                if (TrainerIcon(Pool[index]) is { } icon) bag.SetItemIcon(index, icon);
        }
        Caption(message == "" ? "快速匹配采用标准道馆，按赛制分池。四人房前两位同队，每人从队伍前三只里选两只。加入时采用房主规则。" : message, 55, 668, 1170, 16, message == "" ? Soft : Yellow);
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
        return $"{(r.FourPlayers ? "2v2" : r.Count == 4 ? "单人双打" : "单打")} 6选{r.Count}  ·  {ArenaStage.Names[(int)r.Map]}  ·  {ArenaStage.Times[(int)r.Lighting]}  ·  {Skies[(int)r.Weather]}  ·  {Grounds[(int)r.Terrain]}  ·  {(r.Items ? "背包" : "禁背包")}  ·  耐久×{r.Durability / 100}  ·  {label}";
    }
    private void Waiting(Notice notice)
    {
        Page(notice.Code == null ? "快速匹配" : "私人房间", Summary(notice.Rules!), "取消并返回", () => LeaveOnline());
        PanelAt(280, 166, 720, 360);
        if (notice.Rules!.FourPlayers) Caption($"{((notice.Side & 1) == 0 ? "青队" : "红队")}    ·    还需 {notice.Remaining} 人    /    前两位同队，后两位同队", 300, 465, 680, 17, Yellow, true);
        Caption(notice.Code == null ? "正在寻找同赛制的对手" : "分享此房间码给其他玩家", 300, 216, 680, 22, Soft, true);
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
        PanelAt(50, 101, 1180, 218); PanelAt(50, 341, 1180, 320);
        _ready = Caption("其余玩家正在选队", 78, 113, 450, 18, Soft);
        _clock = Caption("", 967, 111, 230, 21, Yellow, true);
        if (n.Rules.FourPlayers) Caption("搭档的候选阵容", 650, 352, 480, 19, Soft);
        Caption(n.Rules.FourPlayers ? "我的阵容   /   三选二，第一位首发" : _count == 4 ? "我的阵容   /   前两位首发，后两位分别替补" : "我的阵容    /    第一位将首发", 78, 352, 600, 19, Aqua);
        for (int i = 0; i < 6; i++)
        {
            int slot = i, x = 73 + i * 190;
            string rival = n.Opponent![i], mine = i >= 3 && n.Ally != null ? n.Ally[i - 3] : _roster[i].Species;
            Picture(PortraitOf(rival), x + 22, 151, 125, 104);
            Caption(_data.Species[rival].Name, x, 264, 174, 17, Soft, true);
            Picture(PortraitOf(mine), x + 22, 390, 125, 98);
            if (n.Rules.FourPlayers && i >= 3) { Caption(_data.Species[mine].Name, x, 499, 170, 17, Soft, true); continue; }
            Picture(_assets.ImageFor("items", _roster[i].Item), x + 134, 455, 32, 32);
            _cards[i] = ActionButton("", x, 495, 170, () => PickOnline(slot));
            _cards[i].MouseEntered += () => Describe(slot);
        }
        _details = Caption("", 77, 566, 825, 16, Soft);
        Caption(n.Rules.FourPlayers ? "1–3 选队   ·   再次点击撤回   ·   超时自动补齐" : "1–6 选队   ·   再次点击撤回   ·   超时自动补齐", 77, 604, 830, 15);
        _lock = ActionButton("", 921, 576, 279, ConfirmOnline, true, 52);
        UpdateChoices(); Describe(0); Clock(n);
    }
    private void Describe(int i)
    {
        var set = _roster[i];
        _details.Text = string.Join("  /  ", set.Moves.Select(m => _data.Moves[m].Base.Name)) + (set.Gigantamax ? "   ·   超极巨" : "") + "    ·    太晶 " + set.Tera + (set.Item == "" ? "" : "     ·     " + _data.Items[set.Item].Name);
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
            _cards[i].Text = (rank > 0 ? $"#{rank}  " : "") + _data.Species[_roster[i].Species].Name;
            _cards[i].AddThemeStyleboxOverride("normal", Tile(rank == 1 ? new("8a6220") : rank > 0 ? new("13776f") : new("25435e")));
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
