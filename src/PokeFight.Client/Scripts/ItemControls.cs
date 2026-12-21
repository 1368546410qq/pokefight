using Godot;
using System;
using System.Linq;
using System.Collections.Generic;
using PokeFight.Core.Combat;
using static PokeFight.Core.Combat.TrainerItem;

namespace PokeFight.Client;

public partial class Main
{
    internal static readonly TrainerItem[] Pool = Enum.GetValues<TrainerItem>();
    internal static readonly (string Id, string Name)[] Held = [
        ("", "不携带"), ("sitrusberry", "文柚果"), ("lumberry", "木子果"), ("focussash", "气势披带"), ("leftovers", "吃剩的东西"),
        ("choiceband", "讲究头带"), ("choicespecs", "讲究眼镜"), ("choicescarf", "讲究围巾"), ("assaultvest", "突击背心"), ("lifeorb", "生命宝珠"),
        ("whiteherb", "白色香草"), ("weaknesspolicy", "弱点保险"), ("heavydutyboots", "厚底靴"), ("eviolite", "进化奇石"), ("chilanberry", "灯浆果"),
        ("occaberry", "巧可果 · 火"), ("passhoberry", "千香果 · 水"), ("wacanberry", "烛木果 · 电"), ("rindoberry", "罗子果 · 草"), ("yacheberry", "番荔果 · 冰"),
        ("chopleberry", "莲蒲果 · 斗"), ("kebiaberry", "通通果 · 毒"), ("shucaberry", "腰木果 · 地"), ("cobaberry", "棱瓜果 · 飞"), ("payapaberry", "福禄果 · 超"),
        ("tangaberry", "扁樱果 · 虫"), ("chartiberry", "草蚕果 · 岩"), ("kasibberry", "佛柑果 · 幽"), ("habanberry", "莓榴果 · 龙"), ("colburberry", "刺耳果 · 恶"),
        ("babiriberry", "霹霹果 · 钢"), ("roseliberry", "洛玫果 · 妖"), ("damprock", "潮湿岩石"), ("lightclay", "光之黏土"), ("terrainextender", "大地膜")
    ];
    internal static readonly (string Id, string Name)[] Stones = [
        ("absolite", "阿勃梭鲁进化石"), ("absolitez", "阿勃梭鲁进化石 Z"), ("scizorite", "巨钳螳螂进化石"),
        ("greninjite", "甲贺忍蛙进化石"), ("charizarditex", "喷火龙进化石 X"), ("charizarditey", "喷火龙进化石 Y")
    ];
    internal bool IsCrystal(string id) => _data.Items.GetValueOrDefault(id)?.ZMove != null;
    internal string HeldLabel(string id) => _data.Items.GetValueOrDefault(id)?.ZType is { } type ? BattleHud.Element(type).Name + " Z 纯晶" : BattleHud.HeldName(id);
    internal (string Id, string Name)[] Options { get; private set; } = Held;
    private static readonly Key[] ItemKeys = [Key.Z, Key.X, Key.C];
    internal bool BagEnabled { get; private set; } = true;
    private readonly TrainerItem[] _bag = [FullRestore, FullHeal, Revive];
    private readonly string?[] _equipment = new string?[6];
    internal int ItemMenu { get; private set; } = -1;
    internal int ItemHover { get; private set; } = -1;
    internal int PendingRevive { get; private set; } = -1;
    private int? _item;
    private int _target;
    private void ResetItemInput()
    {
        _trigger = Gimmick.None;
        ItemMenu = ItemHover = PendingRevive = -1;
        _item = null;
        _target = 0;
    }
    private void EquipItems()
    {
        if (BagEnabled) World.ConfigureBag(0, _bag);
        for (int i = 0; i < _equipment.Length; i++)
            if (_equipment[i] is string id) World.ConfigureHeldItem(0, i, id);
    }
    private bool PreviewItems(InputEvent ev)
    {
        var key = ev is InputEventKey { Pressed: true, Echo: false } k ? k.Keycode : Key.None;
        var click = ev as InputEventMouseButton;
        bool left = click is { Pressed: true, ButtonIndex: MouseButton.Left };
        if (ItemMenu >= 0)
        {
            bool held = ItemMenu >= TrainerBag.Capacity;
            int count = held ? Options.Length : Pool.Length;
            if (ev is InputEventMouseMotion m) ItemHover = BattleHud.OptionAt(m.Position, count);
            if (key == Key.Escape || click is { Pressed: true, ButtonIndex: MouseButton.Right }) ResetItemInput();
            else if (left)
            {
                int index = BattleHud.OptionAt(click!.Position, count);
                if (index >= 0)
                {
                    if (held) _equipment[ItemMenu - TrainerBag.Capacity] = Options[index].Id;
                    else _bag[ItemMenu] = Pool[index];
                    EquipItems();
                }
                ResetItemInput();
            }
            return true;
        }
        if (key == Key.B || left && BattleHud.BagToggle.HasPoint(click!.Position))
        {
            var picks = World.Teams[0].Order.ToArray();
            BagEnabled = !BagEnabled;
            Setup(Mode, World.PauseTicks);
            World.ConfirmTeam(0, picks, false);
            return true;
        }
        if (click is { Pressed: true, ButtonIndex: MouseButton.Right })
        {
            int card = BattleHud.CardAt(click.Position);
            if (card < 0) return false;
            Hover = card;
            var species = World.Teams[0].Roster[card].Build.Species.Id;
            var crystals = World.Teams[0].Roster[card].Skills.Moves
                .Where(m => _data.Upgrades.TryGetValue(m.Id, out var up) && (up.ZPower != null || up.ZEffect != null || up.ZBoost.ValueKind == System.Text.Json.JsonValueKind.Object))
                .Select(m => m.Base.Type).Distinct().Select(type => _data.Items.Values.Single(i => i.ZType == type).Id);
            Options = [.. Held, .. Stones.Where(x => _data.Items[x.Id].MegaStone!.ContainsKey(species)), .. crystals.Select(id => (id, HeldLabel(id)))];
            ItemMenu = TrainerBag.Capacity + card;
            return true;
        }
        int slot = left ? BattleHud.BagAt(click!.Position, true) : Array.IndexOf(ItemKeys, key);
        if (!BagEnabled || slot < 0) return false;
        ItemMenu = slot;
        return true;
    }

    private bool BattleItems(InputEvent ev)
    {
        if (!BagEnabled) return false;
        var key = ev is InputEventKey { Pressed: true, Echo: false } k ? k.Keycode : Key.None;
        var click = ev as InputEventMouseButton;
        bool left = click is { Pressed: true, ButtonIndex: MouseButton.Left };
        int slot = left ? BattleHud.BagAt(click!.Position, false) : Array.IndexOf(ItemKeys, key);
        if (PendingRevive >= 0)
        {
            int index = left ? BattleHud.ReserveAt(click!.Position) : Array.IndexOf(Bench, key) + 1;
            if (index > 0)
            {
                if (World.CanUseItem(LocalSide, PendingRevive, index)) { _item = PendingRevive; _target = index; }
                PendingRevive = -1;
                return true;
            }
            if (slot == PendingRevive) { PendingRevive = -1; return true; }
        }
        if (slot < 0) return false;
        PendingRevive = -1;
        var team = World.Teams[LocalSide];
        if (team.Bag.Slots[slot].Revives())
        {
            var targets = Enumerable.Range(1, team.Members.Count - 1).Where(i => World.CanUseItem(LocalSide, slot, i)).ToArray();
            if (targets.Length == 0) return true;
            if (targets.Length > 1) { PendingRevive = slot; return true; }
            _target = targets[0];
        }
        else _target = 0;
        _item = slot;
        return true;
    }
}
