using System;
using System.Linq;
using Godot;
using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Skills;
using static PokeFight.Core.Combat.TrainerItem;

namespace PokeFight.Client;

internal partial class BattleHud
{
    internal static readonly Rect2 BagToggle = new(76, 640, 150, 40);
    private static readonly Color Mint = new("79efb7"), Lilac = new("d4a5ff");
    internal static string HeldName(string id) => Main.Held.FirstOrDefault(h => h.Id == id).Name ?? Main.Stones.FirstOrDefault(h => h.Id == id).Name ?? id;
    internal static string Label(TrainerItem i) => i switch
    {
        FullRestore => "全满药",
        FullHeal => "万能药",
        Revive => "活力碎片",
        MaxRevive => "活力块",
        MaxPotion => "全复药",
        HyperPotion => "厉害伤药",
        SuperPotion => "好伤药",
        XAttack => "力量强化",
        XSpAtk => "特攻强化",
        XDefense => "防御强化",
        XSpDef => "特防强化",
        XSpeed => "速度强化",
        XAccuracy => "命中强化",
        DireHit => "要害攻击",
        ParalyzeHeal => "解麻药",
        BurnHeal => "灼伤药",
        IceHeal => "解冻药",
        Antidote => "解毒药",
        Awakening => "解眠药",
        _ => "空槽"
    };
    private static Color Tone(TrainerItem i) => i switch
    {
        Revive or MaxRevive => Gold,
        FullHeal or >= ParalyzeHeal => Lilac,
        >= XAttack and <= DireHit => Main.Sides[0],
        None => new("8293a7"),
        _ => Mint
    };
    private static Rect2 BagRect(int slot, bool preview) => preview ? new(238 + slot * 145, 640, 137, 40) : new(960 + slot * 100, 613, 94, 77);
    internal static int BagAt(Vector2 p, bool preview)
    {
        for (int i = 0; i < 3; i++) if (BagRect(i, preview).HasPoint(p)) return i;
        return -1;
    }
    internal static Rect2 Option(int i) => new(168 + i % 5 * 191, 191 + i / 5 * 50, 180, 44);
    internal static int OptionAt(Vector2 p, int count)
    {
        for (int i = 0; i < count; i++) if (Option(i).HasPoint(p)) return i;
        return -1;
    }
    private void Icon(TrainerItem item, float x, float y, Color color)
    {
        if (item == None) { Box(x - 7, y - 1, 14, 3, color); return; }
        if (Game.TrainerIcon(item) is { } icon)
        {
            DrawTextureRect(icon, new(x - 15, y - 15, 30, 30), false);
            return;
        }
        if (item.Revives())
        {
            for (int i = -3; i <= 3; i++)
            {
                int half = 3 * (4 - Math.Abs(i));
                Box(x - half, y + i * 3, half, 3, color);
                Box(x, y + i * 3, half, 3, color.Darkened(.35f));
            }
            Box(x - 3, y - 6, 3, 6, Colors.White);
            return;
        }
        Box(x - 6, y - 11, 12, 4, color);
        Box(x - 4, y - 7, 8, 4, Frost);
        Plate(x - 10, y - 4, 20, 16, color);
        Box(x - 6, y + 2, 12, 4, Ink);
        Box(x - 2, y - 2, 4, 12, Ink);
    }
    private void PreviewBag(PokemonEntity u)
    {
        Text("1–6 选队    Backspace 撤回    超时自动补齐", 919, 693, 13, Frost);
        Text($"携带  {Game.HeldLabel(u.Build.Item)}    /    右键头像更换", 597, 622, 15, Gold);
        Button(BagToggle, Game.BagEnabled ? "B   背包开启" : "B   纯对战", new("283e55"), Game.BagEnabled ? Mint : Frost);
        if (!Game.BagEnabled) { Text("双方均禁用训练家道具，携带物仍生效", 250, 666, 17, Frost); return; }
        for (int i = 0; i < 3; i++)
        {
            var slot = BagRect(i, true);
            float x = slot.Position.X;
            var item = Game.World.Teams[0].Bag.Slots[i];
            Plate(x, 640, 137, 40, new("1d344a"));
            Text("ZXC"[i].ToString(), x + 10, 666, 17, Tone(item));
            Icon(item, x + 40, 659, Tone(item));
            Text(Label(item), x + 60, 666, 16, Frost);
        }
        Text("点击槽位更换  ·  可重复", 689, 666, 15, Frost);
    }
    private void ItemPicker()
    {
        int index = Game.ItemMenu;
        bool held = index >= 3;
        var team = Game.World.Teams[0];
        var owner = held ? team.Roster[index - 3] : null;
        int count = held ? Game.Options.Length : Main.Pool.Length;
        int height = held ? 125 + (count + 4) / 5 * 50 : 345;
        Box(0, 0, 1280, 720, new("060e20c9"));
        Plate(140, 104, 1000, height, Ink);
        Text(held ? SpeciesName(owner!) + "    /    携带道具" : $"训练家背包    /    {"ZXC"[index]} 槽", 168, 154, 27, Colors.White);
        Text($"剩余 {Game.World.PauseTicks / 60f:F0}s      Esc  返回", 916, 153, 16, Gold);
        for (int i = 0; i < count; i++)
        {
            var r = Option(i);
            bool current = held ? owner!.Build.Item == Game.Options[i].Id : team.Bag.Slots[index] == Main.Pool[i];
            bool hover = Game.ItemHover == i;
            Color bg = current ? Main.Sides[0] : hover ? new("385774") : new("20344c");
            Plate(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y, bg);
            if (!held) Icon(Main.Pool[i], r.Position.X + 28, r.Position.Y + 23, current ? Ink : Tone(Main.Pool[i]));
            Text(held ? Game.Options[i].Name : Label(Main.Pool[i]), r.GetCenter().X + (held ? 0 : 12), r.GetCenter().Y + 6, 18, current ? Ink : Frost, true);
        }
        var help = held ? "每位成员限带一件    ·    讲究系列释放后锁招，换人解除" : "每件仅可使用一次    ·    全背包共享冷却    ·    闪避可取消引导";
        if (held && Game.ItemHover >= 0)
        {
            var choice = Game.Options[Game.ItemHover];
            help = choice.Id switch
            {
                _ when Game.IsCrystal(choice.Id) => "战斗中按 J 待发，再释放同属性招式。再次按 J 取消。",
                _ when Game.ItemHover >= Main.Held.Length => "战斗中按 G 进行 Mega 进化，切换成员后保留形态",
                "" => "清空该成员的携带道具槽",
                "sitrusberry" => "剩余 HP 不超过一半时，回复最大 HP 的 1/4",
                "lumberry" => "自动消耗一次，解除主异常和混乱",
                "focussash" => "满血承受致命一击时保留 1 HP，后续独立攻击段仍可击倒",
                "leftovers" => "每在场 2.5 秒回复最大 HP 的 1/16",
                "choiceband" => "物攻 ×1.5，释放后锁定该招式，离场解除",
                "choicespecs" => "特攻 ×1.5，释放后锁定该招式，离场解除",
                "choicescarf" => "速度 ×1.5，释放后锁定该招式，离场解除",
                "assaultvest" => "特防 ×1.5，无法使用变化招式",
                "lifeorb" => "直接攻击伤害 ×1.3，命中后扣除最大 HP 的 1/10",
                "whiteherb" => "自动消耗一次，清除所有负能力阶级",
                "weaknesspolicy" => "被克制招式命中并存活时，物攻和特攻各提升两级",
                "heavydutyboots" => "登场时免疫入场陷阱",
                "eviolite" => "尚可进化的成员防御和特防 ×1.5",
                "damprock" => "将自己召唤的雨天延长至 45 秒",
                "lightclay" => "将自己施放的反射壁、光墙和极光幕延长至 45 秒",
                "terrainextender" => "将自己施放的场地延长至 45 秒",
                "chilanberry" => "一般属性直接伤害减半，限一次",
                _ => "受到对应属性的克制攻击时，该次伤害减半，限一次"
            };
        }
        if (!held && Game.ItemHover > 0)
        {
            var item = Main.Pool[Game.ItemHover];
            var timing = item.Timing();
            string effect = item switch
            {
                FullRestore => "回满 HP 并解除主异常和混乱",
                FullHeal => "解除主异常和混乱",
                MaxPotion => "回满 HP",
                HyperPotion => "回复 120 HP × 耐久系数",
                SuperPotion => "回复 60 HP × 耐久系数",
                Revive => "复活倒下的替补，恢复一半 HP",
                MaxRevive => "满血复活倒下的替补",
                >= XAttack and <= DireHit => "对应能力提升两级，离场解除",
                _ => "解除对应异常"
            };
            help = $"{Label(item)}    /    引导 {timing.Channel / 60f:F1}s    ·    共享冷却 {timing.Cooldown / 60}s    ·    {effect}";
        }
        Text(help, 168, 104 + height - 17, 16, Gold);
    }
    private void ItemFeedback(SkillEvent ev, Vector3 at, Vector3 end)
    {
        string label = ev.Action == "trainer" && Enum.TryParse<TrainerItem>(ev.MoveId, out var item) ? Label(item) : HeldName(ev.MoveId);
        if (ev.Action == "trainer" && ev.Target > 0) label = $"F{ev.Target} 复活";
        if (ev.Damage > 0) label += $" +{ev.Damage}";
        _effects.Add(new("text", at, end + Vector3.Up * .7f, label, Mint, .95f));
    }
    private void BattleBag()
    {
        var world = Game.World;
        var team = world.Teams[Game.LocalSide];
        var bag = team.Bag;
        var hero = world.Units[Game.LocalSide];
        if (hero.Build.Item != "") Text("携带   " + Game.HeldLabel(hero.Build.Item), 32, 621, 16, Gold, outline: true);
        Text(Game.Watching ? Game.Field.FreeView == null ? "镜头    /    自动跟随" : "镜头    /    自由视角" : "鼠标瞄准    按住蓄力 · 松开发射", 986, 709, 14, Frost, outline: true);
        if (!Game.BagEnabled) { Text("纯对战    /    背包禁用", 1107, 660, 18, Frost, true, true); return; }
        string heading = Game.PendingRevive >= 0 ? "按 F 键选择倒下的替补" : bag.Remaining > 0 ? Game.Watching ? "道具引导中" : "引导中    /    闪避取消" :
            bag.Cooldown > 0 ? $"共享冷却    {bag.Cooldown / 60f:F1}s" : "训练家背包";
        Text(heading, 1107, 602, 16, bag.Cooldown > 0 ? Gold : Frost, true, true);
        for (int i = 0; i < 3; i++)
        {
            var item = bag.Slots[i];
            float x = BagRect(i, false).Position.X;
            bool usingItem = bag.ActiveSlot == i || Game.PendingRevive == i;
            bool ready = world.CanUseItem(Game.LocalSide, i);
            if (item.Revives())
                for (int k = 1; k < team.Members.Count && !ready; k++) ready = world.CanUseItem(Game.LocalSide, i, k);
            var tint = Tone(item);
            Plate(x, 613, 94, 77, usingItem ? tint.Darkened(.67f) : Ink);
            Box(x + 5, 613, 84, 4, ready || usingItem ? tint : new("536578"));
            Text("ZXC"[i].ToString(), x + 16, 648, 18, tint);
            Icon(item, x + 61, 641, tint);
            Text(Label(item), x + 47, 678, 16, ready || usingItem ? Colors.White : new("a0aec2"), true);
        }
        for (int side = 0; side < world.Units.Count; side++)
        {
            var b = world.Teams[side].Bag;
            if (b.Remaining == 0 || b.User != side) continue;
            float t = 1 - b.Remaining / (float)b.ActiveItem.Timing().Channel;
            Vector2 foot = Screen(Game.DisplayPoint(side));
            Vector2 point = Screen(Game.DisplayPoint(side) + Vector3.Up * 2.8f);
            Color tint = Tone(b.ActiveItem);
            var orb = new Vector2(side == 0 ? -22 : 1302, 440).Lerp(foot, t) + Vector2.Up * Mathf.Sin(t * Mathf.Pi) * 128;
            if (b.ActiveItem == MaxRevive)
            {
                Box(foot.X - 32, 0, 64, foot.Y, Gold with { A = .16f });
                Box(foot.X - 6, 0, 12, foot.Y, Gold with { A = .42f });
            }
            DrawCircle(orb, 18, tint with { A = .38f }); DrawCircle(orb, 10, tint); DrawCircle(orb, 5, Colors.White);
            string target = b.Target > 0 && side == Game.LocalSide ? $" → F{b.Target}" : "";
            Text($"{Label(b.ActiveItem)}{target}  {b.Remaining / 60f:F1}s", point.X, point.Y - 8, 17, tint, true, true);
            Bar(point.X - 59, point.Y, 118, 6, t, tint);
        }
    }
}
