using System;
using System.IO;
using System.Linq;
using Godot;
using PokeFight.Core.Data;
using PokeFight.Core.Teams;
using File = System.IO.File;

namespace PokeFight.Client;

public partial class Main
{
    private TextEdit _exchange = null!;
    private Label _validation = null!;
    private void Builder(int slot, string message = "", Species? replacement = null)
    {
        Page("队伍编辑器", "TEAM BUILDER     /     六人单打     ·     联机统一为 Lv. 50", "返回大厅", () => Lobby());
        for (int i = 0; i < 6; i++)
        {
            int index = i;
            var member = _data.Species[_roster[i].Species];
            var b = ActionButton(member.Name, 50 + i * 198, 96, 188, () => Builder(index), i == slot, 54);
            b.Icon = _assets.ImageFor("icons", member.Id);
        }
        PanelAt(50, 170, 280, 480); PanelAt(346, 170, 480, 480); PanelAt(842, 170, 388, 480);
        Caption("图鉴    /    初始形态", 70, 185, 238, 18, Colors.White);
        var filter = Place(new LineEdit { PlaceholderText = "英文名或图鉴编号", ClearButtonEnabled = true }, 68, 230, 244, 38);
        var results = Place(new ItemList { AllowReselect = true }, 68, 282, 244, 346);
        var catalog = _data.Species.Values.Where(p => !p.IsMega && !p.IsGmax && p.Id != "eternatuseternamax").OrderBy(p => p.Num).ThenBy(p => p.Id).ToArray();
        Species[] matches = [];
        void Search(string query)
        {
            string key = Showdown.Id(query);
            results.Clear();
            matches = catalog.Where(p => p.Id.Contains(key) || p.Num.ToString() == key.TrimStart('0')).ToArray();
            foreach (var p in matches) results.AddItem($"{p.Num:0000}   {p.Name}");
        }
        Search(""); filter.TextChanged += Search;
        results.ItemSelected += i => Builder(slot, "已预填该物种，点击应用并保存后生效", matches[i]);
        var current = _roster[slot];
        var species = replacement ?? _data.Species[current.Species];
        bool changed = species.Id != current.Species;
        var abilities = species.Abilities.Values.Where(_data.Abilities.ContainsKey).Distinct().Order().ToArray();
        var items = _data.Items.Keys.OrderByDescending(id => _data.Items[id].MegaStone?.ContainsKey(species.Id) == true).ThenByDescending(id => _data.Items[id].ZType != null || _data.Items[id].ZFrom != null && _data.Items[id].ZUsers.Contains(species.Id)).ThenBy(id => id).Prepend("").ToArray();
        var natures = _data.Natures.Keys.Order().ToArray();
        var types = _data.TypeChart.Keys.Order().Append("Stellar").ToArray();
        var moves = species.Learnset.Where(_data.Upgrades.ContainsKey).Order().Prepend("").ToArray();
        int Find(string[] keys, string value) => Math.Max(0, Array.IndexOf(keys, value));
        Picture(PortraitOf(species.Id), 365, 183, 88, 74);
        Caption(species.Name, 470, 184, 320, 21, Aqua);
        Caption(string.Join(" / ", species.Types) + $"    ·    {moves.Length - 1} 招", 470, 220, 325);
        CheckButton? gmax = species.GmaxMove == null ? null : Place(new CheckButton { Text = "超极巨", ButtonPressed = !changed && current.Gigantamax }, 667, 218, 139, 36);
        Caption("特性", 366, 265, 210); Caption("携带物", 590, 265, 215);
        var ability = SelectBox(abilities.Select(id => _data.Abilities[id].Name), Find(abilities, current.Ability), 366, 296, 212);
        var item = SelectBox(items.Select(id => id == "" ? "不携带" : _data.Items[id].Name), Find(items, current.Item), 590, 296, 216);
        Caption("性格", 366, 341, 210); Caption("太晶属性", 590, 341, 215);
        var nature = SelectBox(natures.Select(id => _data.Natures[id].Name), Find(natures, current.Nature), 366, 371, 212);
        var tera = SelectBox(types.Select(t => t == "Stellar" ? "Stellar · 仅保存" : t), Find(types, changed ? species.Types[0] : current.Tera), 590, 371, 216);
        var choices = new OptionButton[4];
        for (int i = 0; i < 4; i++)
        {
            int pick = changed ? (moves.Length > i + 1 ? i + 1 : 0) : Find(moves, current.Moves.ElementAtOrDefault(i) ?? "");
            choices[i] = SelectBox(moves.Select(m => m == "" ? "空招式" : _data.Moves[m].Base.Name), pick, 366 + i % 2 * 224, 426 + i / 2 * 45, 212);
        }
        var iv = new LineEdit[6]; var ev = new LineEdit[6];
        string[] labels = ["HP", "Atk", "Def", "SpA", "SpD", "Spe"];
        int[] Values(BaseStats b) => [b.Hp, b.Atk, b.Def, b.Spa, b.Spd, b.Spe];
        Caption("IV", 366, 551, 36); Caption("EV", 366, 595, 36);
        for (int i = 0; i < 6; i++)
        {
            int x = 403 + i * 68;
            Caption(labels[i], x, 514, 61, 15, Soft, true);
            LineEdit Number(int value, int y) => Place(new LineEdit { Text = value.ToString(), MaxLength = 3, ExpandToTextLength = false, Alignment = HorizontalAlignment.Center }, x, y, 61, 36);
            iv[i] = Number(Values(current.Ivs)[i], 548); ev[i] = Number(Values(current.Evs)[i], 591);
        }
        Caption("Showdown 队伍文本", 862, 185, 344, 18, Colors.White);
        _exchange = Place(new TextEdit { Text = _codec.Export(_roster), WrapMode = TextEdit.LineWrappingMode.Boundary }, 862, 230, 348, 332);
        _exchange.AddThemeFontSizeOverride("font_size", 14);
        ActionButton("导入文本", 862, 582, 164, () => SaveTeam(_exchange.Text, slot));
        ActionButton("复制已保存队伍", 1036, 582, 174, () =>
        {
            _exchange.Text = _codec.Export(_roster); DisplayServer.ClipboardSet(_exchange.Text); _validation.Text = "已复制 Showdown 文本";
        });
        _validation = Caption(message == "" ? "单项 IV 0–31，EV 0–252，合计 ≤ 510。切换成员前请先应用。" : message, 53, 669, 925, 16, Yellow);
        ActionButton("应用并保存成员", 995, 663, 235, () =>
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
        }, true);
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
