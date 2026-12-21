using Godot;
using PokeFight.Core.Combat;

namespace PokeFight.Client;

public partial class Main
{
    internal bool MegaKey => World.Units[LocalSide].IsMega || World.MegaForm(World.Units[LocalSide]) != null;
    private bool GimmickInput(InputEvent ev)
    {
        var kind = ev switch
        {
            InputEventKey { Pressed: true, Echo: false, Keycode: Key.G } => MegaKey ? Gimmick.Mega : Gimmick.Terastallize,
            InputEventKey { Pressed: true, Echo: false, Keycode: Key.H } => Gimmick.Terastallize,
            InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } b when BattleHud.MegaButton.HasPoint(b.Position) => Gimmick.Mega,
            InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } b when BattleHud.TeraButton.HasPoint(b.Position) => Gimmick.Terastallize,
            _ => Gimmick.None
        };
        if (kind == Gimmick.None) return false;
        if (World.CanActivate(LocalSide, kind)) _trigger = kind;
        return true;
    }
}

internal partial class BattleHud
{
    internal static readonly Rect2 MegaButton = new(960, 517, 145, 54), TeraButton = new(1115, 517, 139, 54);
    private void GimmickBar()
    {
        int slot = Game.LocalSide;
        var world = Game.World;
        var unit = world.Units[slot];
        var tera = Element(unit.PlannedTera);
        void Tile(Rect2 rect, Gimmick kind, string title, string key, Color tint, bool active, bool eligible)
        {
            bool spent = (world.Gimmicks.Used(slot) & kind) != 0;
            bool ready = world.CanActivate(slot, kind);
            string state = active ? "已激活" : spent ? "本局已用" : !world.Gimmicks.Available(slot, kind) ? "已锁定" :
                !eligible ? kind == Gimmick.Mega ? "无对应超级石" : "仅保存" : !ready ? "暂不可用" : Game.Watching ? "可用" : $"按 {key} 激活";
            float x = rect.Position.X, y = rect.Position.Y;
            Color accent = active || ready ? tint : new("99adc1");
            Plate(x, y, rect.Size.X, rect.Size.Y, active ? tint.Darkened(.68f) : Ink);
            Box(x + 6, y, rect.Size.X - 12, 3, accent);
            Text(title, rect.GetCenter().X, y + 23, 16, accent, true);
            Text(state, rect.GetCenter().X, y + 44, 13, Frost, true);
        }
        Tile(MegaButton, Gimmick.Mega, "MEGA", "G", Lilac, unit.IsMega, Game.MegaKey);
        Tile(TeraButton, Gimmick.Terastallize, unit.PlannedTera == "Stellar" ? "太晶 · 星晶" : "太晶 · " + tera.Name, Game.MegaKey ? "H" : "G / H", tera.Tint, unit.Build.TeraType != null, unit.PlannedTera != "Stellar");
    }
}
