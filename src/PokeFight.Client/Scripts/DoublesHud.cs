using System;
using Godot;
using PokeFight.Core.Combat;

namespace PokeFight.Client;

public partial class Main
{
    // PlayerSeat is stable for the entire match. LocalSide is the active input slot.
    internal int PlayerSeat { get; private set; }
    internal PartnerStance Stance { get; private set; }
    private int? _orderSkill;
    private TacticalPartnerAIController _doubleRival = new();
    private void ResetControl(int seat)
    {
        PlayerSeat = LocalSide = seat;
        _trigger = default; _orderSkill = null; Stance = default; _doubleRival = new();
    }
    private void SelectControl(int slot)
    {
        if (slot == LocalSide) return;
        LocalSide = slot;
        _switch = _pivot = _orderSkill = null; _trigger = default; ResetItemInput(); _controls.ClearActions();
        _prediction?.SelectSlot(slot); _offset = Vector3.Zero;
    }
    private void FollowControl()
    {
        if (!World.Doubles || World.FourPlayers) return;
        if (Watching || World.Teams[LocalSide].Alive == 0) SelectControl(World.Controlled(PlayerSeat));
    }
    private bool DoublesInput(InputEvent ev)
    {
        if (!World.Doubles) return false;
        if (World.FourPlayers) return ev is InputEventKey { ShiftPressed: true, Pressed: true } shortcut && Array.IndexOf(Picks, shortcut.Keycode) is >= 0 and < 4;
        int mate = LocalSide ^ 2;
        if (ev is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.Tab) { if (World.Units[mate].Hp > 0) SelectControl(mate); return true; }
            if (key.Keycode == Key.B) { Stance = (PartnerStance)(((int)Stance + 1) % 3); return true; }
            int i = Array.IndexOf(Picks, key.Keycode);
            if (i is >= 0 and < 4 && key.ShiftPressed) { if (World.Units[mate].Hp > 0) _orderSkill = i; return true; }
        }
        if (ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
        {
            if (BattleHud.StanceButton.HasPoint(click.Position)) { Stance = (PartnerStance)(((int)Stance + 1) % 3); return true; }
            if (BattleHud.SwapButton.HasPoint(click.Position)) { if (World.Units[mate].Hp > 0) SelectControl(mate); return true; }
            for (int i = 0; i < 4; i++) if (BattleHud.CommandButton(i).HasPoint(click.Position)) { _orderSkill = i; return true; }
        }
        return false;
    }
    private PokemonEntity Rival(int slot)
    {
        var opposite = World.Units[slot ^ 1];
        if (!World.Doubles) return opposite;
        var other = World.Units[slot ^ 3];
        var p = Point(World.Units[slot]);
        return opposite.Hp == 0 || other.Hp > 0 && p.DistanceSquaredTo(Point(other)) < p.DistanceSquaredTo(Point(opposite)) ? other : opposite;
    }
    private void FrameBattle(float dt, bool reset = false)
    {
        var min = DisplayPoint(0); var max = DisplayPoint(1);
        bool first = true;
        Field.Giant = false;
        for (int i = 0; i < World.Units.Count; i++)
        {
            var unit = World.Units[i];
            Field.Giant |= unit.IsDynamaxed;
            if (!World.Doubles || unit.Hp == 0) continue;
            var p = DisplayPoint(i);
            if (first) { min = max = p; first = false; }
            else { min = min.Min(p); max = max.Max(p); }
        }
        Field.Finisher = World.Doubles ? 0 : _hud.Zoom;
        Field.Update(min, max, dt, reset, World.Doubles);
    }
}

internal partial class BattleHud
{
    internal static readonly Rect2 StanceButton = new(30, 452, 196, 40), SwapButton = new(30, 405, 196, 40);
    internal static Rect2 CommandButton(int i) => new(30, 500 + i * 31, 196, 28);
    private void DoublesStatus()
    {
        var w = Game.World;
        int me = Game.LocalSide, mate = me ^ 2;
        for (int j = 0; j < 4; j++)
        {
            int slot = me ^ (j switch { 0 => 0, 1 => 2, 2 => 1, _ => 3 });
            var u = w.Units[slot];
            int x = j < 2 ? 30 + 231 * j : 794 + 231 * (j - 2);
            var tint = Main.Sides[slot & 1];
            Plate(x, 24, 225, 86, Ink);
            Box(x + 5, 24, 215, 3, j == 0 ? Gold : tint);
            Portrait(u, x + 29, 63, 48);
            FitText(SpeciesName(u), x + 55, 51, 16, 100, Frost);
            Text(j == 0 ? "主控" : j == 1 ? w.FourPlayers ? "队友" : "搭档" : $"对手 {j - 1}", x + 187, 51, 14, j == 0 ? Gold : tint, true);
            Bar(x + 56, 60, 155, 9, (float)u.Hp / u.MaxHp, tint, _trail[slot]);
            string status = u.Hp == 0 ? "倒下" : u.Skills.StunTicks > 0 ? "硬直" : u.HelpingTicks > 0 ? "帮手 ×1.5" : u.Skills.FollowMeTicks > 0 ? "吸引" : u.Skills.ShieldTicks > 0 ? "守住" : u.IsDynamaxed ? "极巨" : Condition(u);
            FitText(status, x + 56, 94, 14, 78, Gold);
            Text($"{u.Hp}/{u.MaxHp}", x + 173, 94, 14, Frost, true);
            if (u.Hp == 0) continue;
            var at = Screen(Game.DisplayPoint(slot) + Vector3.Up * (u.IsDynamaxed ? 5.7f : u.Build.TeraType != null ? 3.2f : 2.15f));
            at.Y = Mathf.Max(170, at.Y);
            var cast = u.Skills.Cast;
            var label = j == 0 ? "▼ 主控" : j == 1 ? w.FourPlayers ? "队友" : "AI" : $"敌 {j - 1}";
            if (cast is { Released: false })
            {
                Bar(at.X - 36, at.Y + 6, 72, 4, (float)cast.Elapsed / Math.Max(1, cast.ChargeTicks), tint);
                label += " · " + MoveName(cast.Move);
            }
            Text(label, at.X, at.Y, 15, j == 0 ? Gold : tint, true, true);
            var guards = w.Side(slot & 1);
            if (guards.WideGuard + guards.QuickGuard > 0)
            {
                var foot = Screen(Game.DisplayPoint(slot));
                var color = guards.WideGuard > 0 ? new Color("55e1ff") : Gold;
                DrawArc(foot, 46, -Mathf.Pi, 0, 24, color, 4, true);
                Text(guards.WideGuard > 0 ? "广域防守" : "快速防守", foot.X, foot.Y + 24, 14, color, true, true);
            }
        }
        if (w.FourPlayers || Game.Watching) return;
        var ally = w.Units[mate];
        Button(SwapButton, ally.Hp > 0 ? "Tab   交换主控" : "搭档已倒下", Ink, Frost);
        string stance = Game.Stance switch { PartnerStance.Balanced => "自由协同", PartnerStance.DefensiveDodge => "保守保命", _ => "集火我的目标" };
        Button(StanceButton, "B   " + stance, new("25445a"), Gold);
        for (int i = 0; i < ally.Skills.Moves.Count; i++)
        {
            var rect = CommandButton(i); float y = rect.Position.Y;
            bool pending = w.Partner(me).Pending?.Slot == i;
            Plate(30, y, 196, 28, pending ? new("705020") : Ink);
            Text($"Shift {i + 1}", 39, y + 19, 13, Main.Sides[me & 1]);
            FitText(MoveName(ally.Skills.Moves[i]), 94, y + 19, 14, 80, Frost);
            int cd = ally.Skills.Cooldown(i);
            bool expired = ally.Skills.Moves[i].Id == "fakeout" && w.ActiveTicks - ally.EnteredAt >= 300;
            Text(ally.Hp == 0 ? "—" : expired ? "超时" : pending ? "待发" : cd > 0 ? $"{cd / 60f:F1}" : "就绪", 201, y + 19, 13, cd > 0 ? Frost : Gold, true);
        }
    }
}
