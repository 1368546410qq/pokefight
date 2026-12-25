using System;
using System.Collections.Generic;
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
    private bool _builderReturnOffline;
    private string _builderQuery = "";
    private double _builderScroll;
    private Control? _builderEditorHost;
    private Control? _builderSlotsHost;
    private Control? _pickerOverlay;
    private TeamSet? _builderDraft;
    private int _builderDraftSlot = -1;
    private int _builderSlot;
    private ItemList? _catalogList;
    private LineEdit? _catalogFilter;

    private static readonly string[] TierFilters = ["全部", "AG", "Uber", "OU", "UUBL", "UU", "RU", "NU", "PU", "LC"];

    private sealed record PickerChoice(string Id, string Title, string Subtitle, string SearchText, Texture2D? Icon = null, Color? Tint = null);

    private void Builder(int slot, string message = "", Species? replacement = null, bool? returnToOffline = null)
    {
        if (returnToOffline is bool r) _builderReturnOffline = r;
        _builderSlot = slot;
        _pickerOverlay = null;

        if (replacement != null)
        {
            var baseSet = _roster[slot];
            bool changedSp = replacement.Id != baseSet.Species;
            var abKeys = replacement.Abilities.Values.Where(_data.Abilities.ContainsKey).Distinct().Order().ToArray();
            var mvKeys = replacement.Learnset.Where(_data.Upgrades.ContainsKey).Order().ToArray();
            _builderDraftSlot = slot;
            _builderDraft = baseSet with
            {
                Species = replacement.Id,
                Gigantamax = !changedSp && baseSet.Gigantamax,
                Nickname = changedSp ? "" : baseSet.Nickname,
                Gender = changedSp ? "" : baseSet.Gender,
                Ability = changedSp ? (abKeys.FirstOrDefault() ?? "") : baseSet.Ability,
                Item = changedSp ? "" : baseSet.Item,
                Tera = changedSp ? replacement.Types[0] : baseSet.Tera,
                Moves = changedSp ? mvKeys.Take(4).ToArray() : baseSet.Moves
            };
        }
        else if (_builderDraftSlot != slot || _builderDraft == null)
        {
            _builderDraftSlot = slot;
            _builderDraft = _roster[slot];
        }

        string backText = _builderReturnOffline ? "返回单机选队" : "返回大厅";
        void ExitBuilder()
        {
            _builderDraft = null;
            _builderDraftSlot = -1;
            if (_builderReturnOffline)
            {
                _builderReturnOffline = false;
                UseCustomTeam = true;
                ClosePage();
                ResetBattle();
            }
            else Lobby();
        }

        var pointSummary = TierPoints.EvaluateTeam(_data, _roster, _builderDoublesPoints);
        string budgetTag = $"排位分 {pointSummary.TotalPoints} / {pointSummary.Budget}" + (pointSummary.IsLegal ? " · 合法" : " · 超出上限!");
        Page("队伍编成", $"TEAM BUILDER     /     {budgetTag}     ·     Lv. 50", backText, ExitBuilder);

        // Top 6-slot team strip host (rebuilt cleanly when saving/switching slots)
        _builderSlotsHost = Place(new Control(), 0, 82, 1280, 88);
        RenderBuilderSlots();

        // Point budget toggle button
        ActionButton(_builderDoublesPoints ? "计分:双打" : "计分:单打", 1066, 144, 164, () =>
        {
            _builderDoublesPoints = !_builderDoublesPoints;
            Builder(slot, message);
        }, false, 28).AddThemeFontSizeOverride("font_size", 12);

        // Static panel backgrounds
        PanelAt(50, 174, 290, 476);
        PanelAt(352, 174, 514, 476);
        PanelAt(878, 174, 352, 476);

        // === Left: Persistent Chinese/English/Dex# Catalog (NEVER jumps scroll!) ===
        var catalog = _data.Species.Values
            .Where(p => !p.IsMega && !p.IsGmax && p.Id != "eternatuseternamax")
            .OrderBy(p => p.Num).ThenBy(p => p.Id)
            .ToArray();
        Species[] matches = [];
        Caption("图鉴检索（中/英文/编号）", 68, 184, 250, 15, Colors.White);
        SelectBox(TierFilters, Math.Max(0, Array.IndexOf(TierFilters, _builderTierFilter)), 68, 212, 100, i =>
        {
            _builderTierFilter = TierFilters[i];
            _builderScroll = 0;
            PopulateCatalog();
        });
        _catalogFilter = Place(new LineEdit { Text = _builderQuery, PlaceholderText = "如：喷火龙 / 6", ClearButtonEnabled = true }, 176, 212, 148, 38);
        _catalogList = Place(new ItemList { AllowReselect = true }, 68, 258, 256, 376);
        _catalogList.AddThemeFontSizeOverride("font_size", 13);

        void PopulateCatalog()
        {
            if (_catalogList == null) return;
            _catalogList.Clear();
            matches = catalog.Where(p =>
            {
                string tier = (_builderDoublesPoints ? (p.DoublesTier ?? p.Tier) : p.Tier) ?? "Untiered";
                if (_builderTierFilter != "全部" && !tier.Equals(_builderTierFilter, StringComparison.OrdinalIgnoreCase)) return false;
                return Localization.MatchesQuery(p.Id, p.Name, _data.Zh.SpeciesName(p.Id, p.Name), p.Num, _builderQuery);
            }).ToArray();
            int selectedIdx = -1;
            string curSp = _builderDraft?.Species ?? _roster[_builderSlot].Species;
            for (int i = 0; i < matches.Length; i++)
            {
                var p = matches[i];
                string tier = (_builderDoublesPoints ? (p.DoublesTier ?? p.Tier) : p.Tier) ?? "Untiered";
                int pts = TierPoints.CostForTier(tier);
                string zh = _data.Zh.SpeciesName(p.Id, p.Name);
                _catalogList.AddItem($"{p.Num:0000} {zh} [{tier}·{pts}分]");
                if (p.Id == curSp) selectedIdx = i;
            }
            if (selectedIdx >= 0) _catalogList.Select(selectedIdx);
            CallDeferred(nameof(RestoreCatalogScroll));
        }

        _catalogFilter.TextChanged += q =>
        {
            _builderQuery = q;
            _builderScroll = 0;
            PopulateCatalog();
        };
        _catalogList.ItemSelected += i =>
        {
            if (_catalogList == null || i < 0 || i >= matches.Length) return;
            _builderScroll = _catalogList.GetVScrollBar().Value;
            var picked = matches[i];
            var baseSet = _roster[_builderSlot];
            bool changedSp = picked.Id != baseSet.Species;
            var abKeys = picked.Abilities.Values.Where(_data.Abilities.ContainsKey).Distinct().Order().ToArray();
            var mvKeys = picked.Learnset.Where(_data.Upgrades.ContainsKey).Order().ToArray();
            _builderDraft = baseSet with
            {
                Species = picked.Id,
                Gigantamax = !changedSp && baseSet.Gigantamax,
                Nickname = changedSp ? "" : baseSet.Nickname,
                Gender = changedSp ? "" : baseSet.Gender,
                Ability = changedSp ? (abKeys.FirstOrDefault() ?? "") : baseSet.Ability,
                Item = changedSp ? "" : baseSet.Item,
                Tera = changedSp ? picked.Types[0] : baseSet.Tera,
                Moves = changedSp ? mvKeys.Take(4).ToArray() : baseSet.Moves
            };
            _validation.Text = $"已预填 {_data.Zh.SpeciesName(picked.Id, picked.Name)}，点击「应用并保存成员」后生效";
            RenderBuilderCenter();
        };
        PopulateCatalog();

        // === Center: Dynamic Editor Host (swapped in-place, zero scroll reset!) ===
        _builderEditorHost = Place(new Control(), 352, 174, 514, 476);

        // === Right: Showdown Exchange (English export, EN+ZH import) ===
        Caption("Showdown 文本（支持中/英文导入）", 894, 184, 320, 15, Colors.White);
        _exchange = Place(new TextEdit { Text = _codec.Export(_roster), WrapMode = TextEdit.LineWrappingMode.Boundary }, 894, 214, 320, 366);
        _exchange.AddThemeFontSizeOverride("font_size", 13);
        ActionButton("导入文本", 894, 592, 152, () => SaveTeam(_exchange.Text, _builderSlot), false, 40);
        ActionButton("复制英文文本", 1058, 592, 156, () =>
        {
            _exchange.Text = _codec.Export(_roster);
            DisplayServer.ClipboardSet(_exchange.Text);
            _validation.Text = "已复制标准 Showdown 英文队伍文本";
        }, false, 40);

        _validation = Caption(message == "" ? "单项 IV 0–31，EV 0–252，合计 ≤ 510；排位限总携带分 ≤ 20。" : message, 53, 669, 920, 15, ChampionsTheme.Gold);
        ActionButton("应用并保存成员", 988, 662, 242, () =>
        {
            if (_builderDraft == null) return;
            var species = _data.Species[_builderDraft.Species];
            if (string.IsNullOrEmpty(_builderDraft.Ability) || !species.Abilities.Values.Contains(_builderDraft.Ability))
            {
                _validation.Text = "该形态没有可用特性";
                return;
            }
            var draft = _roster.ToArray();
            draft[_builderSlot] = _builderDraft with
            {
                Moves = _builderDraft.Moves.Where(m => !string.IsNullOrEmpty(m)).Distinct().ToArray()
            };
            SaveTeam(_codec.Export(draft), _builderSlot);
        }, true, 44);

        RenderBuilderCenter();
    }

    private void RestoreCatalogScroll()
    {
        if (IsInstanceValid(_catalogList) && _builderScroll > 0)
            _catalogList!.GetVScrollBar().Value = _builderScroll;
    }

    private void RenderBuilderSlots()
    {
        if (_builderSlotsHost == null || !IsInstanceValid(_builderSlotsHost)) return;
        foreach (Node child in _builderSlotsHost.GetChildren()) { child.QueueFree(); }
        var pointSummary = TierPoints.EvaluateTeam(_data, _roster, _builderDoublesPoints);
        for (int i = 0; i < 6; i++)
        {
            int index = i;
            var sp = _data.Species[_roster[i].Species];
            string zhName = _data.Zh.SpeciesName(sp.Id, sp.Name);
            var mp = pointSummary.Members[i];
            int bond = _profile.GetFriendship(sp.Id);
            var b = new Button
            {
                Text = $"{zhName}\n{mp.EffectiveTier} · {mp.Points}分  ♥{bond}",
                Position = new(50 + i * 198, 4),
                Size = new(188, 58),
                FocusMode = Control.FocusModeEnum.None,
                ClipText = true,
                Icon = _assets.ImageFor("icons", sp.Id)
            };
            bool active = i == _builderSlot;
            b.AddThemeStyleboxOverride("normal", ChampionsTheme.Card(active ? Aqua : new("203a56"), active ? Aqua.Lightened(.25f) : ChampionsTheme.CardBorder, 10, 1));
            b.AddThemeStyleboxOverride("hover", ChampionsTheme.Card(active ? ChampionsTheme.CyanHover : new("2e5275"), ChampionsTheme.Cyan, 10, 1));
            if (active) foreach (string state in new[] { "font_color", "font_hover_color" }) b.AddThemeColorOverride(state, new("072030"));
            b.AddThemeFontSizeOverride("font_size", 13);
            b.Pressed += () =>
            {
                if (_catalogList != null) _builderScroll = _catalogList.GetVScrollBar().Value;
                _builderDraft = null;
                _builderDraftSlot = -1;
                Builder(index);
            };
            _builderSlotsHost.AddChild(b);
        }
        bool legal = pointSummary.IsLegal;
        _builderSlotsHost.AddChild(new ColorRect { Color = new("1d324c"), Position = new(50, 68), Size = new(1000, 10) });
        float ratio = Math.Clamp((float)pointSummary.TotalPoints / pointSummary.Budget, 0f, 1f);
        _builderSlotsHost.AddChild(new ColorRect { Color = legal ? ChampionsTheme.Cyan : ChampionsTheme.Crimson, Position = new(50, 68), Size = new(1000 * ratio, 10) });
    }

    private void RenderBuilderCenter()
    {
        if (_builderEditorHost == null || !IsInstanceValid(_builderEditorHost) || _builderDraft == null) return;
        foreach (Node child in _builderEditorHost.GetChildren()) { child.QueueFree(); }

        T Add<T>(T node, int x, int y, int w, int h) where T : Control
        {
            _builderEditorHost.AddChild(node);
            node.Position = new(x, y); node.Size = new(w, h);
            return node;
        }
        Label Lab(string text, int x, int y, int w, int size = 13, Color? tint = null, bool center = false)
        {
            var l = Add(new Label
            {
                Text = text,
                ClipText = true,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left
            }, x, y, w, size + 12);
            l.AddThemeFontSizeOverride("font_size", size);
            l.AddThemeColorOverride("font_color", tint ?? ChampionsTheme.TextMuted);
            return l;
        }
        Button Selector(string text, int x, int y, int w, Action onClick, Texture2D? icon = null, Color? accent = null)
        {
            var btn = Add(new Button
            {
                Text = text,
                FocusMode = Control.FocusModeEnum.None,
                ClipText = true,
                Alignment = HorizontalAlignment.Left,
                Icon = icon
            }, x, y, w, 36);
            btn.AddThemeStyleboxOverride("normal", ChampionsTheme.Card(new("1b324e"), accent ?? ChampionsTheme.CardBorder, 8, 1));
            btn.AddThemeStyleboxOverride("hover", ChampionsTheme.Card(new("27496f"), ChampionsTheme.Cyan, 8, 1));
            btn.AddThemeFontSizeOverride("font_size", 13);
            btn.Pressed += onClick;
            return btn;
        }
        Button MiniBtn(string text, int x, int y, int w, int h, Action onClick, int fontSize = 11)
        {
            var btn = Add(new Button { Text = text, FocusMode = Control.FocusModeEnum.None, ClipText = true }, x, y, w, h);
            btn.AddThemeStyleboxOverride("normal", ChampionsTheme.Card(new("203a56"), ChampionsTheme.CardBorder, 7, 1));
            btn.AddThemeStyleboxOverride("hover", ChampionsTheme.Card(new("2e5275"), ChampionsTheme.Cyan, 7, 1));
            btn.AddThemeFontSizeOverride("font_size", fontSize);
            btn.Pressed += onClick;
            return btn;
        }

        var draft = _builderDraft;
        var species = _data.Species[draft.Species];
        string spZh = _data.Zh.SpeciesName(species.Id, species.Name);
        var memberBond = _profile.GetBond(species.Id);
        var evalMember = TierPoints.EvaluateMember(_data, draft, _builderDoublesPoints);

        var tex = PortraitOf(species.Id);
        Add(new TextureRect
        {
            Texture = tex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            MouseFilter = Control.MouseFilterEnum.Ignore
        }, 14, 6, 78, 70);

        Lab($"{spZh}  ({species.Name})", 100, 6, 290, 19, ChampionsTheme.Cyan);
        string typeZh = string.Join(" / ", species.Types.Select(t => _data.Zh.TypeName(t)));
        Lab($"{typeZh}  ·  {evalMember.EffectiveTier}({evalMember.Points}分{(evalMember.MegaAdjusted ? "·Mega" : "")})  ·  ♥{memberBond.Friendship}({memberBond.BondTitle})", 100, 38, 396, 13, ChampionsTheme.Gold);
        if (species.GmaxMove != null)
        {
            var gmax = Add(new CheckButton { Text = "超极巨", ButtonPressed = draft.Gigantamax }, 394, 6, 108, 32);
            gmax.Toggled += on => _builderDraft = _builderDraft! with { Gigantamax = on };
        }

        // === Searchable Ability Picker ===
        Lab("特性（点击搜索）", 16, 76, 220, 12);
        string abText = _data.Abilities.TryGetValue(draft.Ability, out var abDef)
            ? $"🔍 {_data.Zh.AbilityName(abDef.Id, abDef.Name)}" : "🔍 选择特性";
        Selector(abText, 16, 100, 232, () =>
        {
            var opts = species.Abilities.Values.Where(_data.Abilities.ContainsKey).Distinct().Order()
                .Select(id =>
                {
                    var a = _data.Abilities[id];
                    string zh = _data.Zh.AbilityName(id, a.Name);
                    string desc = _data.Zh.AbilityDesc(id, a.Description);
                    return new PickerChoice(id, $"{zh}  ·  {a.Name}", desc, $"{zh} {a.Name} {id} {desc}");
                }).ToArray();
            OpenBuilderPicker("选择特性", opts, draft.Ability, chosen =>
            {
                _builderDraft = _builderDraft! with { Ability = chosen };
                RenderBuilderCenter();
            });
        });

        // === Searchable Held Item Picker ===
        Lab("携带道具（点击搜索，★ 匹配专属石/Z纯晶）", 262, 76, 244, 12);
        string itemText = draft.Item == "" ? "🔍 不携带道具"
            : _data.Items.TryGetValue(draft.Item, out var itDef) ? $"🔍 {_data.Zh.ItemName(itDef.Id, itDef.Name)}" : "🔍 选择道具";
        Selector(itemText, 262, 100, 236, () =>
        {
            var list = new List<PickerChoice> { new("", "不携带道具", "清除携带物", "不携带 无 none empty clear") };
            var sorted = _data.Items.Values
                .OrderByDescending(i => i.MegaStone?.ContainsKey(species.Id) == true)
                .ThenByDescending(i => i.ZType != null || (i.ZFrom != null && i.ZUsers.Contains(species.Id)))
                .ThenBy(i => _data.Zh.ItemName(i.Id, i.Name));
            foreach (var it in sorted)
            {
                bool matchMega = it.MegaStone?.ContainsKey(species.Id) == true;
                bool matchZ = it.ZType != null || (it.ZFrom != null && it.ZUsers.Contains(species.Id));
                string prefix = matchMega ? "★[Mega] " : matchZ ? "★[Z] " : "";
                string zh = _data.Zh.ItemName(it.Id, it.Name);
                string desc = _data.Zh.ItemDesc(it.Id, it.Description);
                list.Add(new(it.Id, $"{prefix}{zh}  ·  {it.Name}", desc, $"{zh} {it.Name} {it.Id} {desc}",
                    _assets.ImageFor("items", it.Id), matchMega || matchZ ? ChampionsTheme.Gold : null));
            }
            OpenBuilderPicker("搜索携带道具", list.ToArray(), draft.Item, chosen =>
            {
                _builderDraft = _builderDraft! with { Item = chosen };
                RenderBuilderCenter();
            });
        }, draft.Item == "" ? null : _assets.ImageFor("items", draft.Item));

        // === Searchable Nature Picker ===
        Lab("性格（点击搜索）", 16, 144, 220, 12);
        string natText = _data.Natures.TryGetValue(draft.Nature, out var natDef)
            ? $"🔍 {_data.Zh.NatureSummary(natDef.Id, natDef.Name)}" : "🔍 选择性格";
        Selector(natText, 16, 168, 232, () =>
        {
            var opts = _data.Natures.Values.OrderBy(n => n.Id)
                .Select(n =>
                {
                    string sum = _data.Zh.NatureSummary(n.Id, n.Name);
                    return new PickerChoice(n.Id, $"{sum}  ·  {n.Name}", sum, $"{sum} {n.Name} {n.Id}");
                }).ToArray();
            OpenBuilderPicker("搜索性格", opts, draft.Nature, chosen =>
            {
                _builderDraft = _builderDraft! with { Nature = chosen };
                RenderBuilderCenter();
            });
        });

        // === Searchable Tera Type Picker ===
        Lab("太晶属性（点击搜索）", 262, 144, 220, 12);
        string teraText = draft.Tera == "Stellar" ? "🔍 星晶（仅保存）" : $"🔍 {_data.Zh.TypeName(draft.Tera)}";
        Selector(teraText, 262, 168, 236, () =>
        {
            var opts = _data.TypeChart.Keys.Order().Append("Stellar")
                .Select(t =>
                {
                    string zh = t == "Stellar" ? "星晶（仅保存）" : _data.Zh.TypeName(t);
                    var tint = t == "Stellar" ? ChampionsTheme.Gold : BattleHud.Element(t).Tint;
                    return new PickerChoice(t, $"{zh}  ·  {t}", $"太晶属性：{zh}", $"{zh} {t}", Tint: tint);
                }).ToArray();
            OpenBuilderPicker("选择太晶属性", opts, draft.Tera, chosen =>
            {
                _builderDraft = _builderDraft! with { Tera = chosen };
                RenderBuilderCenter();
            });
        }, accent: draft.Tera == "Stellar" ? ChampionsTheme.Gold : BattleHud.Element(draft.Tera).Tint);

        // === 4 Searchable Move Slots + Info/VFX Line ===
        var moveInfo = Lab("点击任意招式槽即可搜索招式、查看机制与特效说明", 16, 294, 484, 12, ChampionsTheme.Cyan);
        var learnable = species.Learnset.Where(_data.Upgrades.ContainsKey).Order().ToArray();
        for (int i = 0; i < 4; i++)
        {
            int slotIdx = i;
            string curMove = draft.Moves.ElementAtOrDefault(i) ?? "";
            string label = curMove == "" ? "🔍 （空招式）"
                : _data.Moves.TryGetValue(curMove, out var md)
                    ? $"🔍 {_data.Zh.MoveName(curMove, md.Base.Name)} [{_data.Zh.TypeName(md.Base.Type)}]"
                    : $"🔍 {curMove}";
            Color? mTint = curMove != "" && _data.Moves.TryGetValue(curMove, out var md2) ? BattleHud.Element(md2.Base.Type).Tint : null;
            Selector(label, 16 + i % 2 * 246, 214 + i / 2 * 40, 234, () =>
            {
                var list = new List<PickerChoice> { new("", "（清空该招式槽）", "移除此招式", "空 清空 remove clear") };
                foreach (string mid in learnable)
                {
                    if (!_data.Moves.TryGetValue(mid, out var mv)) continue;
                    string zh = _data.Zh.MoveName(mid, mv.Base.Name);
                    string typeLabel = _data.Zh.TypeName(mv.Base.Type);
                    string cat = mv.Base.Category switch { "Physical" => "物", "Special" => "特", _ => "变" };
                    string lungeTag = mv.Realtime.Archetype == "melee_strike" ? " · 突进" : "";
                    string title = $"{zh} [{typeLabel}·{cat}·{(mv.Base.BasePower > 0 ? mv.Base.BasePower.ToString() : "—")}·CD{mv.CooldownSec:0.#}s{lungeTag}]";
                    string desc = _data.Zh.MoveDesc(mid, mv.Base.Description);
                    string vfx = _data.Zh.MoveVfx(mid);
                    list.Add(new(mid, title, $"{desc} | {vfx}", $"{zh} {mv.Base.Name} {mid} {typeLabel} {mv.Base.Type} {cat} {desc} {lungeTag}",
                        Tint: BattleHud.Element(mv.Base.Type).Tint));
                }
                OpenBuilderPicker($"选择第 {slotIdx + 1} 招式", list.ToArray(), curMove, chosen =>
                {
                    var arr = _builderDraft!.Moves.ToList();
                    while (arr.Count < 4) arr.Add("");
                    arr[slotIdx] = chosen;
                    _builderDraft = _builderDraft with { Moves = arr.Where(m => m != "").Distinct().ToArray() };
                    RenderBuilderCenter();
                });
            }, accent: mTint);
        }
        string firstMv = draft.Moves.FirstOrDefault() ?? "";
        if (firstMv != "" && _data.Moves.TryGetValue(firstMv, out var fmd))
        {
            string tag = fmd.Realtime.Archetype == "melee_strike" ? " [近战突进]" : "";
            moveInfo.Text = $"{_data.Zh.MoveName(firstMv)}{tag} · {fmd.Base.BasePower}威力 · CD {fmd.CooldownSec:F2}s · {_data.Zh.MoveDesc(firstMv, fmd.Base.Description)}";
        }

        // === IV / EV Grid + Quick Spreads ===
        var iv = new LineEdit[6]; var ev = new LineEdit[6];
        string[] labels = ["HP", "攻击", "防御", "特攻", "特防", "速度"];
        int[] Values(BaseStats b) => [b.Hp, b.Atk, b.Def, b.Spa, b.Spd, b.Spe];
        var evSumLabel = Lab("", 16, 322, 148, 12);
        void SyncStatsToDraft()
        {
            int R(LineEdit f) => int.TryParse(f.Text, out int v) ? Math.Clamp(v, 0, 252) : 0;
            int RI(LineEdit f) => int.TryParse(f.Text, out int v) ? Math.Clamp(v, 0, 31) : 31;
            _builderDraft = _builderDraft! with
            {
                Ivs = new(RI(iv[0]), RI(iv[1]), RI(iv[2]), RI(iv[3]), RI(iv[4]), RI(iv[5])),
                Evs = new(R(ev[0]), R(ev[1]), R(ev[2]), R(ev[3]), R(ev[4]), R(ev[5]))
            };
            int sum = ev.Sum(f => int.TryParse(f.Text, out int v) ? v : 0);
            evSumLabel.Text = $"努力值：{sum}/510";
            evSumLabel.AddThemeColorOverride("font_color", sum > 510 ? ChampionsTheme.Crimson : ChampionsTheme.Gold);
        }
        void ApplySpread(int[] arr)
        {
            for (int i = 0; i < 6; i++) ev[i].Text = arr[i].ToString();
            SyncStatsToDraft();
        }
        MiniBtn("物攻速", 170, 320, 62, 24, () => ApplySpread([4, 252, 0, 0, 0, 252]));
        MiniBtn("特攻速", 236, 320, 62, 24, () => ApplySpread([4, 0, 0, 252, 0, 252]));
        MiniBtn("物耐盾", 302, 320, 62, 24, () => ApplySpread([252, 0, 252, 0, 4, 0]));
        MiniBtn("特耐盾", 368, 320, 62, 24, () => ApplySpread([252, 0, 4, 0, 252, 0]));
        MiniBtn("清零", 434, 320, 62, 24, () => ApplySpread([0, 0, 0, 0, 0, 0]));

        Lab("个体", 16, 384, 36, 12);
        Lab("努力", 16, 424, 36, 12);
        for (int i = 0; i < 6; i++)
        {
            int x = 56 + i * 74;
            Lab(labels[i], x, 350, 66, 12, center: true);
            LineEdit Num(int val, int y) => Add(new LineEdit { Text = val.ToString(), MaxLength = 3, Alignment = HorizontalAlignment.Center }, x, y, 66, 34);
            iv[i] = Num(Values(draft.Ivs)[i], 380);
            ev[i] = Num(Values(draft.Evs)[i], 420);
            iv[i].TextChanged += _ => SyncStatsToDraft();
            ev[i].TextChanged += _ => SyncStatsToDraft();
        }
        SyncStatsToDraft();
    }

    private void OpenBuilderPicker(string title, PickerChoice[] choices, string currentId, Action<string> onPick)
    {
        CloseBuilderPicker();
        _pickerOverlay = new Control { Size = new(1280, 720), Theme = _theme };
        _page!.AddChild(_pickerOverlay);
        var backdrop = new ColorRect { Color = new("061326c8"), Size = new(1280, 720) };
        _pickerOverlay.AddChild(backdrop);

        var card = new Panel { Position = new(260, 56), Size = new(760, 608) };
        card.AddThemeStyleboxOverride("panel", ChampionsTheme.Card(ChampionsTheme.HeaderBg, ChampionsTheme.Cyan, 14, 2));
        _pickerOverlay.AddChild(card);

        var heading = new Label { Text = title, Position = new(288, 76), Size = new(500, 30) };
        heading.AddThemeFontSizeOverride("font_size", 21);
        heading.AddThemeColorOverride("font_color", ChampionsTheme.Cyan);
        _pickerOverlay.AddChild(heading);

        var closeBtn = new Button { Text = "取消  Esc", Position = new(882, 74), Size = new(112, 34), FocusMode = Control.FocusModeEnum.None };
        closeBtn.AddThemeStyleboxOverride("normal", ChampionsTheme.Card(new("243f5c"), ChampionsTheme.CardBorder, 8, 1));
        closeBtn.Pressed += CloseBuilderPicker;
        _pickerOverlay.AddChild(closeBtn);

        var search = new LineEdit { PlaceholderText = "输入中文名、英文名、属性或效果关键词即时搜索…", ClearButtonEnabled = true, Position = new(288, 118), Size = new(704, 42) };
        _pickerOverlay.AddChild(search);

        var list = new ItemList { AllowReselect = true, Position = new(288, 170), Size = new(704, 380) };
        list.AddThemeConstantOverride("v_separation", 6);
        list.AddThemeFontSizeOverride("font_size", 14);
        _pickerOverlay.AddChild(list);

        var detail = new Label { Text = "", Position = new(288, 560), Size = new(570, 86), AutowrapMode = TextServer.AutowrapMode.WordSmart, ClipText = true };
        detail.AddThemeFontSizeOverride("font_size", 13);
        detail.AddThemeColorOverride("font_color", ChampionsTheme.Gold);
        _pickerOverlay.AddChild(detail);

        var okBtn = new Button { Text = "确认选择", Position = new(874, 574), Size = new(118, 44), FocusMode = Control.FocusModeEnum.None };
        okBtn.AddThemeStyleboxOverride("normal", ChampionsTheme.Card(Aqua, Aqua.Lightened(.2f), 9, 1));
        okBtn.AddThemeColorOverride("font_color", new("072030"));
        _pickerOverlay.AddChild(okBtn);

        PickerChoice[] filtered = [];
        void Refresh(string q)
        {
            string trimmed = q.Trim();
            list.Clear();
            filtered = trimmed.Length == 0
                ? choices
                : choices.Where(c => c.SearchText.Contains(trimmed, StringComparison.OrdinalIgnoreCase)).ToArray();
            int curIdx = 0;
            for (int i = 0; i < filtered.Length; i++)
            {
                var c = filtered[i];
                int idx = list.AddItem(c.Title, c.Icon);
                if (c.Tint is { } t) list.SetItemCustomFgColor(idx, t);
                if (c.Id == currentId && trimmed.Length == 0) curIdx = i;
            }
            if (filtered.Length > 0)
            {
                list.Select(curIdx);
                list.EnsureCurrentIsVisible();
                detail.Text = filtered[curIdx].Subtitle;
            }
            else detail.Text = "无匹配结果，请尝试其他关键词";
        }

        void ConfirmSelected()
        {
            var sel = list.GetSelectedItems();
            if (sel.Length == 0 || sel[0] < 0 || sel[0] >= filtered.Length) return;
            string pickedId = filtered[sel[0]].Id;
            CloseBuilderPicker();
            onPick(pickedId);
        }

        list.ItemSelected += i => { if (i >= 0 && i < filtered.Length) detail.Text = filtered[i].Subtitle; };
        list.ItemActivated += _ => ConfirmSelected();
        okBtn.Pressed += ConfirmSelected;
        search.TextChanged += Refresh;
        search.TextSubmitted += _ => ConfirmSelected();
        search.GuiInput += ev =>
        {
            if (ev is not InputEventKey { Pressed: true } key) return;
            if (key.Keycode == Key.Escape) { CloseBuilderPicker(); search.AcceptEvent(); return; }
            if (key.Keycode is Key.Up or Key.Down && filtered.Length > 0)
            {
                int idx = list.GetSelectedItems().FirstOrDefault();
                int next = Math.Clamp(idx + (key.Keycode == Key.Up ? -1 : 1), 0, filtered.Length - 1);
                list.Select(next);
                list.EnsureCurrentIsVisible();
                detail.Text = filtered[next].Subtitle;
                search.AcceptEvent();
            }
        };
        Refresh("");
        search.GrabFocus();
    }

    private void CloseBuilderPicker()
    {
        if (_pickerOverlay != null && IsInstanceValid(_pickerOverlay))
        {
            _pickerOverlay.QueueFree();
            _pickerOverlay = null;
        }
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
            _builderDraft = parsed[slot];
            _builderDraftSlot = slot;
            _exchange.Text = _codec.Export(parsed);
            RenderBuilderSlots();
            RenderBuilderCenter();
            _validation.Text = "队伍校验通过，已保存（单机与联机均生效）";
        }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException) { _validation.Text = e.Message; }
    }
}
