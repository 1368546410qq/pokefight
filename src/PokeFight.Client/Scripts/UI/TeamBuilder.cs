using System;
using System.IO;
using System.Linq;
using Godot;
using PokeFight.Core.Data;
using PokeFight.Core.Profiles;
using PokeFight.Core.Teams;
using File = System.IO.File;

namespace PokeFight.Client;

public partial class Main
{
    private TextEdit _exchange = null!;
    private Label _validation = null!;
    private string _builderTierFilter = "全部";
    private bool _builderDoublesPoints;

    private static readonly string[] TierFilters = ["全部", "AG", "Uber", "OU", "UUBL", "UU", "RU", "NU", "PU", "LC"];

    private void Builder(int slot, string message = "", Species? replacement = null)
    {
        var pointSummary = TierPoints.EvaluateTeam(_data, _roster, _builderDoublesPoints);
        string budgetTag = $"排位分 {pointSummary.TotalPoints} / {pointSummary.Budget}" + (pointSummary.IsLegal ? " · 合法" : " · 超出上限!");
        Page("队伍编成", $"TEAM BUILDER     /     {budgetTag}     ·     Lv. 50", "返回大厅", () => Lobby());

        // Top 6-slot team strip with tier point pills & friendship hearts
        for (int i = 0; i < 6; i++)
        {
            int index = i;
            var sp = _data.Species[_roster[i].Species];
            string zhName = _data.Zh.SpeciesName(sp.Id, sp.Name);
            var mp = pointSummary.Members[i];
            int bond = _profile.GetFriendship(sp.Id);
            var b = ActionButton($"{zhName}\n{mp.EffectiveTier} · {mp.Points}分  ♥{bond}", 50 + i * 198, 86, 188, () => Builder(index), i == slot, 58);
            b.AddThemeFontSizeOverride("font_size", 13);
            b.Icon = _assets.ImageFor("icons", sp.Id);
        }

        // Point budget bar right below slots
        bool legal = pointSummary.IsLegal;
        Place(new ColorRect { Color = new("1d324c") }, 50, 150, 1000, 10);
        float ratio = Math.Clamp((float)pointSummary.TotalPoints / pointSummary.Budget, 0f, 1f);
        Place(new ColorRect { Color = legal ? ChampionsTheme.Cyan : ChampionsTheme.Crimson }, 50, 150, (int)(1000 * ratio), 10);
        ActionButton(_builderDoublesPoints ? "计分:双打" : "计分:单打", 1066, 144, 164, () => { _builderDoublesPoints = !_builderDoublesPoints; Builder(slot, message, replacement); }, false, 28).AddThemeFontSizeOverride("font_size", 12);

        PanelAt(50, 174, 290, 476);
        PanelAt(352, 174, 514, 476);
        PanelAt(878, 174, 352, 476);

        // Left: Chinese/English/Dex# catalog with Tier filter
        Caption("图鉴检索（支持中/英文/编号）", 68, 184, 250, 15, Colors.White);
        var tierBox = SelectBox(TierFilters, Math.Max(0, Array.IndexOf(TierFilters, _builderTierFilter)), 68, 212, 100, i => { _builderTierFilter = TierFilters[i]; Builder(slot, message, replacement); });
        var filter = Place(new LineEdit { PlaceholderText = "如：喷火龙 / 6", ClearButtonEnabled = true }, 176, 212, 148, 38);
        var results = Place(new ItemList { AllowReselect = true }, 68, 258, 256, 376);
        results.AddThemeFontSizeOverride("font_size", 13);

        var catalog = _data.Species.Values
            .Where(p => !p.IsMega && !p.IsGmax && p.Id != "eternatuseternamax")
            .OrderBy(p => p.Num).ThenBy(p => p.Id)
            .ToArray();
        Species[] matches = [];
        void Search(string query)
        {
            results.Clear();
            matches = catalog.Where(p =>
            {
                string tier = (_builderDoublesPoints ? (p.DoublesTier ?? p.Tier) : p.Tier) ?? "Untiered";
                if (_builderTierFilter != "全部" && !tier.Equals(_builderTierFilter, StringComparison.OrdinalIgnoreCase)) return false;
                return Localization.MatchesQuery(p.Id, p.Name, _data.Zh.SpeciesName(p.Id, p.Name), p.Num, query);
            }).ToArray();
            foreach (var p in matches)
            {
                string tier = (_builderDoublesPoints ? (p.DoublesTier ?? p.Tier) : p.Tier) ?? "Untiered";
                int pts = TierPoints.CostForTier(tier);
                string zh = _data.Zh.SpeciesName(p.Id, p.Name);
                results.AddItem($"{p.Num:0000} {zh} [{tier}·{pts}分]");
            }
        }
        Search("");
        filter.TextChanged += Search;
        results.ItemSelected += i => Builder(slot, "已预填该宝可梦，点击「应用并保存成员」后生效", matches[i]);

        // Center: Build configuration in full Chinese
        var current = _roster[slot];
        var species = replacement ?? _data.Species[current.Species];
        bool changed = species.Id != current.Species;
        string spZh = _data.Zh.SpeciesName(species.Id, species.Name);
        var memberBond = _profile.GetBond(species.Id);
        var evalMember = TierPoints.EvaluateMember(_data, changed ? current with { Species = species.Id, Item = "" } : current, _builderDoublesPoints);

        var abilities = species.Abilities.Values.Where(_data.Abilities.ContainsKey).Distinct().Order().ToArray();
        var items = _data.Items.Keys
            .OrderByDescending(id => _data.Items[id].MegaStone?.ContainsKey(species.Id) == true)
            .ThenByDescending(id => _data.Items[id].ZType != null || _data.Items[id].ZFrom != null && _data.Items[id].ZUsers.Contains(species.Id))
            .ThenBy(id => _data.Zh.ItemName(id, _data.Items[id].Name))
            .Prepend("").ToArray();
        var natures = _data.Natures.Keys.Order().ToArray();
        var types = _data.TypeChart.Keys.Order().Append("Stellar").ToArray();
        var moves = species.Learnset.Where(_data.Upgrades.ContainsKey).Order().Prepend("").ToArray();
        int Find(string[] keys, string value) => Math.Max(0, Array.IndexOf(keys, value));

        Picture(PortraitOf(species.Id), 366, 180, 78, 70);
        Caption($"{spZh}  ({species.Name})", 452, 180, 290, 19, ChampionsTheme.Cyan);
        string typeZh = string.Join(" / ", species.Types.Select(t => _data.Zh.TypeName(t)));
        Caption($"{typeZh}  ·  {evalMember.EffectiveTier}({evalMember.Points}分{(evalMember.MegaAdjusted ? "·Mega" : "")})  ·  ♥{memberBond.Friendship}({memberBond.BondTitle})", 452, 212, 390, 13, ChampionsTheme.Gold);
        CheckButton? gmax = species.GmaxMove == null ? null : Place(new CheckButton { Text = "超极巨", ButtonPressed = !changed && current.Gigantamax }, 746, 180, 108, 32);

        Caption("特性", 368, 250, 220, 13, ChampionsTheme.TextMuted);
        Caption("携带道具", 614, 250, 220, 13, ChampionsTheme.TextMuted);
        var ability = SelectBox(abilities.Select(id => _data.Zh.AbilityName(id, _data.Abilities[id].Name)), Find(abilities, current.Ability), 368, 276, 232);
        var item = SelectBox(items.Select(id => id == "" ? "不携带道具" : _data.Zh.ItemName(id, _data.Items[id].Name)), Find(items, current.Item), 614, 276, 236);

        Caption("性格", 368, 318, 220, 13, ChampionsTheme.TextMuted);
        Caption("太晶属性", 614, 318, 220, 13, ChampionsTheme.TextMuted);
        var nature = SelectBox(natures.Select(id => _data.Zh.NatureSummary(id, _data.Natures[id].Name)), Find(natures, current.Nature), 368, 344, 232);
        var tera = SelectBox(types.Select(t => t == "Stellar" ? "星晶（仅保存）" : _data.Zh.TypeName(t)), Find(types, changed ? species.Types[0] : current.Tera), 614, 344, 236);

        // Move selectors + live Move & VFX preview label
        var moveInfoLabel = Caption("悬停或选择招式查看机制与特效说明", 368, 466, 484, 12, ChampionsTheme.Cyan);
        var choices = new OptionButton[4];
        for (int i = 0; i < 4; i++)
        {
            int pick = changed ? (moves.Length > i + 1 ? i + 1 : 0) : Find(moves, current.Moves.ElementAtOrDefault(i) ?? "");
            int slotIdx = i;
            choices[i] = SelectBox(
                moves.Select(m => m == "" ? "（空招式）" : $"{_data.Zh.MoveName(m, _data.Moves[m].Base.Name)} [{_data.Zh.TypeName(_data.Moves[m].Base.Type)}]"),
                pick, 368 + i % 2 * 246, 392 + i / 2 * 38, 234,
                sel =>
                {
                    string mid = moves[sel];
                    if (mid == "") { moveInfoLabel.Text = "空招式槽位"; return; }
                    var md = _data.Moves[mid];
                    string desc = _data.Zh.MoveDesc(mid, md.Base.Description);
                    string vfx = _data.Zh.MoveVfx(mid);
                    string tag = md.Realtime.Archetype == "melee_strike" ? " [近战突进]" : "";
                    moveInfoLabel.Text = $"{_data.Zh.MoveName(mid)}{tag} · {md.Base.BasePower}威力 · CD {md.CooldownSec:F2}s · {desc} {vfx}";
                    _ = slotIdx;
                });
        }
        // Show first selected move description initially
        string initMove = choices[0].Selected > 0 ? moves[choices[0].Selected] : "";
        if (initMove.Length > 0)
        {
            var md = _data.Moves[initMove];
            moveInfoLabel.Text = $"{_data.Zh.MoveName(initMove)} · {md.Base.BasePower}威力 · CD {md.CooldownSec:F2}s · {_data.Zh.MoveDesc(initMove, md.Base.Description)}";
        }

        // IV / EV grid + quick spread presets
        var iv = new LineEdit[6]; var ev = new LineEdit[6];
        string[] labels = ["HP", "攻击", "防御", "特攻", "特防", "速度"];
        int[] Values(BaseStats b) => [b.Hp, b.Atk, b.Def, b.Spa, b.Spd, b.Spe];
        var evSumLabel = Caption("", 368, 496, 170, 12, ChampionsTheme.TextMuted);
        void RefreshEvSum()
        {
            int sum = ev.Sum(f => int.TryParse(f.Text, out int v) ? v : 0);
            evSumLabel.Text = $"努力值：{sum}/510";
            evSumLabel.AddThemeColorOverride("font_color", sum > 510 ? ChampionsTheme.Crimson : ChampionsTheme.Gold);
        }
        void ApplySpread(int[] arr)
        {
            for (int i = 0; i < 6; i++) ev[i].Text = arr[i].ToString();
            RefreshEvSum();
        }
        ActionButton("物攻速", 522, 494, 62, () => ApplySpread([4, 252, 0, 0, 0, 252]), false, 24).AddThemeFontSizeOverride("font_size", 11);
        ActionButton("特攻速", 588, 494, 62, () => ApplySpread([4, 0, 0, 252, 0, 252]), false, 24).AddThemeFontSizeOverride("font_size", 11);
        ActionButton("物耐盾", 654, 494, 62, () => ApplySpread([252, 0, 252, 0, 4, 0]), false, 24).AddThemeFontSizeOverride("font_size", 11);
        ActionButton("特耐盾", 720, 494, 62, () => ApplySpread([252, 0, 4, 0, 252, 0]), false, 24).AddThemeFontSizeOverride("font_size", 11);
        ActionButton("清零", 786, 494, 62, () => ApplySpread([0, 0, 0, 0, 0, 0]), false, 24).AddThemeFontSizeOverride("font_size", 11);

        Caption("个体", 368, 558, 36, 12, ChampionsTheme.TextMuted);
        Caption("努力", 368, 598, 36, 12, ChampionsTheme.TextMuted);
        for (int i = 0; i < 6; i++)
        {
            int x = 408 + i * 74;
            Caption(labels[i], x, 524, 66, 12, ChampionsTheme.TextMuted, true);
            LineEdit Number(int value, int y) => Place(new LineEdit { Text = value.ToString(), MaxLength = 3, Alignment = HorizontalAlignment.Center }, x, y, 66, 34);
            iv[i] = Number(Values(current.Ivs)[i], 554);
            ev[i] = Number(Values(current.Evs)[i], 594);
            ev[i].TextChanged += _ => RefreshEvSum();
        }
        RefreshEvSum();

        // Right: Showdown Exchange (English export, EN+ZH import)
        Caption("Showdown 文本（支持中/英文导入）", 894, 184, 320, 15, Colors.White);
        _exchange = Place(new TextEdit { Text = _codec.Export(_roster), WrapMode = TextEdit.LineWrappingMode.Boundary }, 894, 214, 320, 366);
        _exchange.AddThemeFontSizeOverride("font_size", 13);
        ActionButton("导入文本", 894, 592, 152, () => SaveTeam(_exchange.Text, slot), false, 40);
        ActionButton("复制英文文本", 1058, 592, 156, () =>
        {
            _exchange.Text = _codec.Export(_roster);
            DisplayServer.ClipboardSet(_exchange.Text);
            _validation.Text = "已复制标准 Showdown 英文队伍文本";
        }, false, 40);

        _validation = Caption(message == "" ? "单项 IV 0–31，EV 0–252，合计 ≤ 510；排位限总携带分 ≤ 20。" : message, 53, 669, 920, 15, ChampionsTheme.Gold);
        ActionButton("应用并保存成员", 988, 662, 242, () =>
        {
            int Read(LineEdit field) => int.TryParse(field.Text, out int value) ? value : -1;
            BaseStats Stats(LineEdit[] f) => new(Read(f[0]), Read(f[1]), Read(f[2]), Read(f[3]), Read(f[4]), Read(f[5]));
            if (ability.Selected < 0) { _validation.Text = "该形态没有可用特性"; return; }
            var draft = _roster.ToArray();
            draft[slot] = current with
            {
                Species = species.Id,
                Gigantamax = gmax?.ButtonPressed == true,
                Nickname = changed ? "" : current.Nickname,
                Gender = changed ? "" : current.Gender,
                Ability = abilities[ability.Selected],
                Item = items[item.Selected],
                Tera = types[tera.Selected],
                Nature = natures[nature.Selected],
                Moves = choices.Select(b => moves[b.Selected]).Where(m => m != "").ToArray(),
                Ivs = Stats(iv),
                Evs = Stats(ev)
            };
            SaveTeam(_codec.Export(draft), slot);
        }, true, 44);
        _ = tierBox;
    }

    private void SaveTeam(string text, int slot)
    {
        try
        {
            var parsed = _codec.Import(text);
            if (_testRole == null)
            {
                File.WriteAllText(TeamFile + ".tmp", _codec.Export(parsed));
                File.Move(TeamFile + ".tmp", TeamFile, true);
            }
            _roster = parsed;
            Builder(slot, "队伍校验通过，已保存");
        }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException) { _validation.Text = e.Message; }
    }
}
