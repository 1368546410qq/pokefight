using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;

namespace PokeFight.Client;

public partial class Main
{
    private readonly Dictionary<string, string> _labNames = [];
    private void LoadLabNames()
    {
        if (_labNames.Count != 0) return;
        var path = Path.Combine(_labRoot, "tools", "moves-design", "data", "names_zh.json");
        if (!File.Exists(path)) return;
        try
        {
            using var names = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var entry in names.RootElement.EnumerateObject())
                if (entry.Value.TryGetProperty("zh", out var name) && name.GetString() is string text)
                    _labNames[entry.Name] = text;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            GD.PushWarning(e.Message);
        }
    }

    private void OpenLabPicker(LabAction command)
    {
        var lab = Lab!;
        _controls = new();
        LoadLabNames();
        _page = new Control { Size = new(1280, 720), Theme = _theme };
        GetNode<CanvasLayer>("HUD").AddChild(_page);
        Place(new ColorRect { Color = new("061427bd") }, 0, 0, 1280, 720);
        PanelAt(282, 40, 716, 640);
        string title = command switch
        {
            LabAction.Player => "选择出招方",
            LabAction.Target => "选择陪练",
            LabAction.Response => "陪练的反击招式",
            _ => $"配置  {"QERF"[command - LabAction.Q]}  键招式"
        };
        Caption(title, 311, 62, 340, 23, Aqua);
        ActionButton("取消   Esc", 844, 62, 122, ClosePage, false, 36);
        var filter = Place(new LineEdit { PlaceholderText = "输入英文名、编号、ID 或已有中文名", ClearButtonEnabled = true }, 311, 115, 654, 44);
        var list = Place(new ItemList { AllowReselect = true }, 311, 172, 654, 422);
        list.AddThemeConstantOverride("v_separation", 9);
        var count = Caption("", 311, 612, 470);
        bool species = command is LabAction.Player or LabAction.Target;
        var rows = species
            ? lab.Data.Species.Values.OrderBy(m => m.Num).ThenBy(m => m.Id, StringComparer.Ordinal)
                .Select(m =>
                {
                    string zh = lab.Data.Zh.SpeciesName(m.Id, BattleHud.SpeciesLabel(m));
                    string types = string.Join(" / ", m.Types.Select(t => lab.Data.Zh.TypeName(t)));
                    return (m.Id, Label: $"#{m.Num:0000}    {zh}    {(zh == m.Name ? "" : m.Name + "    ")}{m.Id}    {types}");
                })
            : lab.Data.Moves.Values.OrderBy(m => m.Realtime.Vfx.TryGetProperty("rank", out var rank) && rank.ValueKind == JsonValueKind.Number && rank.TryGetInt32(out var order) ? order : int.MaxValue).ThenBy(m => m.Id, StringComparer.Ordinal)
                .Select(m =>
                {
                    string zh = lab.Data.Zh.MoveName(m.Id, _labNames.GetValueOrDefault(m.Id, BattleHud.MoveName(m)));
                    return (m.Id, Label: $"{(lab.Data.CustomMoves.Contains(m.Id) ? "精修" : "兜底")}    #{m.Base.Num}    {zh}    {m.Base.Name}    {m.Id}");
                });
        var entries = rows.ToArray();
        void Filter(string query)
        {
            query = query.Trim();
            list.Clear();
            foreach (var item in entries.Where(r => r.Label.Contains(query, StringComparison.OrdinalIgnoreCase))
                         .OrderByDescending(r => r.Id.Equals(query, StringComparison.OrdinalIgnoreCase)))
            {
                int index = list.AddItem(item.Label);
                list.SetItemMetadata(index, item.Id);
                list.SetItemCustomFgColor(index, !species && lab.Data.CustomMoves.Contains(item.Id) ? Aqua : Colors.White);
            }
            count.Text = $"{list.ItemCount} / {entries.Length}    双击或回车应用，重置战斗";
            if (list.ItemCount > 0) { list.Select(0); list.EnsureCurrentIsVisible(); }
        }
        void Apply(long index)
        {
            if (_page == null || index < 0 || index >= list.ItemCount) return;
            string id = list.GetItemMetadata((int)index).AsString();
            if (command == LabAction.Player) lab.Player = id;
            else if (command == LabAction.Target) lab.Target = id;
            else if (command == LabAction.Response) lab.Response = id;
            else
            {
                int slot = command - LabAction.Q;
                int previous = Array.IndexOf(lab.Slots, id);
                if (previous >= 0) lab.Slots[previous] = lab.Slots[slot];
                lab.Slots[slot] = id;
                lab.Selected = slot;
            }
            ClosePage();
            RestartLab();
        }
        void Confirm()
        {
            if (list.GetSelectedItems() is [var i]) Apply(i);
        }
        ActionButton("应用", 845, 609, 120, Confirm, true, 40);
        list.ItemActivated += Apply;
        filter.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Keycode: Key.Up or Key.Down } key || list.ItemCount == 0) return;
            int index = list.GetSelectedItems().FirstOrDefault();
            list.Select(Math.Clamp(index + (key.Keycode == Key.Up ? -1 : 1), 0, list.ItemCount - 1));
            list.EnsureCurrentIsVisible();
            filter.AcceptEvent();
        };
        filter.TextChanged += Filter;
        filter.TextSubmitted += _ => Confirm();
        Filter("");
        filter.GrabFocus();
    }
}
