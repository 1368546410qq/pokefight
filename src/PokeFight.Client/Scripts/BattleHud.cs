using Godot;
using PokeFight.Core.Formulas;
using System;
using System.Collections.Generic;
using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Skills;

namespace PokeFight.Client;

internal partial class BattleHud : Control
{
    internal Main Game = null!;
    private static readonly Color Ink = new("101c30f2"), Frost = new("d9edec"), Gold = new("ffda65");
    private readonly SystemFont _font = new() { FontNames = ["Microsoft YaHei UI", "Noto Sans CJK SC", "PingFang SC", "Arial"], FontWeight = 650 };
    private readonly float[] _trail = [1, 1, 1, 1];
    private sealed record Effect(string Action, Vector3 From, Vector3 To, string Message, Color Color, float Life)
    {
        public float Age;
    }
    private readonly List<Effect> _effects = [];
    private Vector2 Screen(Vector3 p) => Game.Lens.UnprojectPosition(p);
    public override void _Ready() => TextureFilter = TextureFilterEnum.Nearest;
    public void Clear() { _powerWorld = null; _effects.Clear(); Array.Fill(_trail, 1); }
    public void Feedback(SkillEvent e, Vector3 oldPosition)
    {
        Vector3 at = Main.Point(Game.World.Units[e.Slot]) + Vector3.Up;
        var end = new Vector3(e.Point.X * .001f, 1, e.Point.Z * .001f);
        if (e.Action == "z_release") StartFinisher(e);
        if (e.Action is "trainer" or "held") ItemFeedback(e, at, end);
        if (e.Action == "switch") _trail[e.Slot] = (float)Game.World.Units[e.Slot].Hp / Game.World.Units[e.Slot].MaxHp;
        if (e.Action is "hit" or "hazard")
            _effects.Add(new("text", at, end, "−" + e.Damage, e.Slot == Game.LocalSide ? Gold : new("ff8b77"), .8f));
        if (e.Action == "disguise") _effects.Add(new("text", at, end, "画皮破裂", Gold, .85f));
        if (e.Action == "apply_damage" && e.MoveId == "thunder") _effects.Add(new("bolt", end + Vector3.Up * 6, end, "", Gold, .25f));
        if (e.Action == "hit" && e.MoveId == "suckerpunch")
            _effects.Add(new("slash", at, end, "", new("cf76ff"), .34f));
        if (e.Action == "blink")
        {
            _effects.Add(new("blink", oldPosition + Vector3.Up, end, "", new("efaaff"), .34f));
            _effects.Add(new("text", at, end, "防反！", new("e9afff"), .95f));
        }
        if (e.Action == "projectile") _effects.Add(new("orb", at, end, "", Main.Sides[e.Slot & 1], .07f));
        if (e.Action == "apply_damage" && e.MoveId == "thunderbolt" && Game.World.Units[e.Slot].Skills.Cast != null)
        {
            var wheel = Game.World.Units[e.Slot].Skills.Cast!.Wheel;
            var pt = wheel.Along(Game.World.ClearRange(wheel));
            _effects.Add(new("bolt", at, new(pt.X * .001f, at.Y, pt.Z * .001f), "", Gold, .18f));
        }
    }
    public void Update(float dt)
    {
        for (int i = 0; i < Game.World.Units.Count; i++)
        {
            var unit = Game.World.Units[i];
            _trail[i] = unit.Hp == 0 ? 0 : Mathf.MoveToward(_trail[i], (float)unit.Hp / unit.MaxHp, dt * .27f);
        }
        for (int i = _effects.Count - 1; i >= 0; i--)
        {
            _effects[i].Age += dt;
            if (_effects[i].Age > _effects[i].Life) _effects.RemoveAt(i);
        }

    }
    private void Box(float x, float y, float w, float h, Color color) => DrawRect(new(x, y, w, h), color);
    private void Text(string text, float x, float y, int size, Color color, bool center = false, bool outline = false)
    {
        if (center) x -= _font.GetStringSize(text, fontSize: size).X / 2;
        var pos = new Vector2(Mathf.Round(x), Mathf.Round(y));
        if (outline) DrawStringOutline(_font, pos, text, fontSize: size, size: 5, modulate: Ink);
        DrawString(_font, pos, text, fontSize: size, modulate: color);
    }
    private void FitText(string text, float x, float y, int size, float width, Color tint)
    {
        while (size > 12 && _font.GetStringSize(text, fontSize: size).X > width) size--;
        if (_font.GetStringSize(text, fontSize: size).X > width)
        {
            while (text.Length > 0 && _font.GetStringSize(text + "…", fontSize: size).X > width) text = text[..^1];
            text += "…";
        }
        Text(text, x, y, size, tint);
    }
    private void Plate(float x, float y, float w, float h, Color color)
    {
        Box(x + 5, y, w - 10, h, color);
        Box(x, y + 5, 5, h - 10, color);
        Box(x + w - 5, y + 5, 5, h - 10, color);
    }
    private void Bar(float x, float y, float width, float height, float amount, Color tint, float trail = 0)
    {
        Box(x - 2, y - 2, width + 4, height + 4, Ink);
        Box(x, y, width, height, new("38495c"));
        if (trail > 0) Box(x, y, width * trail, height, Frost);
        Box(x, y, width * amount, height, tint);
        Box(x, y, width * amount, 2, tint.Lightened(.48f));
    }
    private void Status(int slot)
    {
        var unit = Game.World.Units[slot];
        bool left = slot == Game.LocalSide;
        int x = left ? 32 : 834;
        int start = left ? x + 94 : x + 22;
        Color color = Main.Sides[slot];
        Plate(x, 25, 414, 86, Ink);
        Box(x + 6, 25, 402, 3, color);
        int avatar = left ? x + 10 : x + 332;
        Plate(avatar, 34, 72, 68, new("29374b"));
        Portrait(unit, avatar + 36, 68, 64);
        FitText(SpeciesName(unit), start, 59, 21, 96, Colors.White);
        var element = Element(unit.Build.SingleType ?? unit.Build.Species.Types[0]);
        Text(element.Name, start + 99, 58, 14, element.Tint);
        if (unit.Build.SingleType == null && unit.Build.Species.Types.Length == 2)
        {
            var second = Element(unit.Build.Species.Types[1]);
            Text(second.Name, start + 104 + element.Name.Length * 14, 58, 14, second.Tint);
        }
        Text(Condition(unit), start + 165, 58, 14, Gold);
        Text($"{unit.Hp} / {unit.MaxHp}", start + 242, 58, 17, Frost, true);
        Bar(start, 70, 298, 14, (float)unit.Hp / unit.MaxHp, unit.Hp < unit.MaxHp * .25f ? Gold : color, _trail[slot]);
        for (int j = 1; j < 10; j++) Box(start + 29.8f * j, 70, 1, 14, new("17253966"));
        var conditions = unit.Conditions;
        string restrictions = (conditions.Taunt > 0 ? "挑衅  " : "") + (conditions.Encore > 0 ? "再来一次  " : "") +
            (conditions.Disable > 0 ? "定身  " : "") + (conditions.Confusion > 0 ? "混乱  " : "") + (unit.BoundTicks > 0 ? "束缚  " : "") +
            (conditions.HealBlock > 0 ? "回复封锁  " : "") + (unit.Skills.StunTicks > 0 ? "硬直  " : "") + (unit.DisguiseBroken ? "破皮  " : "");
        var badge = (unit.IsMega ? "MEGA  " : "") + (unit.Build.TeraType != null ? "太晶·" + element.Name + "  " : "");
        if (unit.IsDynamaxed) badge += (unit.IsGigantamax ? "超极巨" : "极巨") + $" {unit.DynamaxTicks / 60f:F1}s  ";
        if (unit.ZReady) badge += "Z 待发  ";
        FitText(badge + restrictions, start, 103, 13, 299, Gold);
        var side = Game.World.Side(slot);
        string buffs = Timed("反射壁", side.Reflect) + Timed("光墙", side.LightScreen) + Timed("极光幕", side.AuroraVeil) + Timed("顺风", side.Tailwind);
        if (buffs.Length > 0) Text(buffs, x + 2, 157, 14, Main.Sides[slot], outline: true);
        var point = Screen(Game.DisplayPoint(slot) + Vector3.Up * (unit.IsDynamaxed ? 5.9f : unit.Build.TeraType == null ? 2.18f : 3.2f));
        if (unit.Hp == 0) return;
        // Shift a high cast label beside the crest when the top panels cover its normal position.
        if (point.Y < 182 && (unit.Build.TeraType != null || unit.IsDynamaxed))
        {
            point.X += point.X < 640 ? -100 : 100;
            point.Y = 194;
        }
        if (unit.Skills.CounterTicks > 0 || unit.Skills.ShieldTicks > 0)
            Text(unit.Skills.CounterTicks > 0 ? "突袭警戒" : unit.Skills.MaxGuard ? "极巨防壁" : "守住", point.X, point.Y - 14, 18, Colors.White, true, true);
        else if (unit.Skills.Cast is { Released: false } cast)
        {
            Bar(point.X - 42, point.Y - 6, 84, 6, (float)cast.Elapsed / cast.ChargeTicks, color);
            string move = MoveName(cast.Move);
            Text(move, point.X, point.Y - 15, 16, Colors.White, true, true);
        }
        else DrawColoredPolygon([point + new Vector2(-8, -8), point + new Vector2(8, -8), point + new Vector2(0, 1)], color);
    }
    private static string Timed(string label, int ticks) => ticks > 0 ? $"{label} {(ticks + 59) / 60}s   " : "";
    private void FieldStatus()
    {
        var w = Game.World;
        var weather = w.Weather switch
        {
            Weather.Rain => "雨天",
            Weather.HeavyRain => "始源之海",
            Weather.Snow => "雪天",
            Weather.Sandstorm => "沙暴",
            Weather.StrongWinds => "乱流",
            Weather.Sun => "大晴天",
            Weather.HarshSun => "终结之地",
            _ => ""
        };
        var terrain = w.Terrain switch
        {
            Terrain.Electric => "电气场地",
            Terrain.Grassy => "青草场地",
            Terrain.Misty => "薄雾场地",
            Terrain.Psychic => "精神场地",
            _ => ""
        };
        var text = (Timed(weather, w.WeatherTicks) + Timed(terrain, w.TerrainTicks) + Timed("戏法空间", w.TrickRoomTicks) + Timed("重力", w.GravityTicks)).Trim();
        if (text.Length == 0) return;
        Plate(449, 104, 382, 34, Ink);
        Text(text, 640, 127, w.GravityTicks > 0 ? 13 : 15, Frost, true);
    }
    private void Skills()
    {
        var hero = Game.World.Units[Game.LocalSide];
        for (int j = 0; j < hero.Skills.Moves.Count; j++)
        {
            int x = 344 + j * 150;
            int slot = hero.Conditions.Encore > 0 ? hero.Conditions.EncoreSlot : j;
            var move = DamageFormula.ResolveMove(hero.Build, hero.Skills.Moves[slot]);
            var (type, hue) = Element(move.Base.Type);
            var category = move.Base.Category switch { "Physical" => "物理", "Special" => "特殊", _ => "变化" };
            var skill = hero.Skills;
            int cd = skill.Cooldown(slot);
            bool itemLocked = hero.ItemLocks(slot);
            string locked = itemLocked ? hero.Build.Item == "assaultvest" ? "突击背心" : "讲究锁定" :
                move.Id == "fakeout" && Game.World.ActiveTicks - hero.EnteredAt >= 300 ? "入场超时" :
                Game.World.Teams[Game.LocalSide].Bag is { Remaining: > 0 } bag && bag.User == Game.LocalSide ? "道具引导" :
                hero.Conditions.Taunt > 0 && move.Base.Category == "Status" ? "挑衅" :
                hero.Conditions.Torment > 0 && hero.Conditions.LastSlot == slot ? "禁连用" :
                hero.Build.Gravity && move.Id is "fly" or "bounce" or "skydrop" ? "重力" :
                hero.Conditions.Disable > 0 && hero.Conditions.DisabledSlot == slot ? "定身" :
                hero.Build.Status == MajorStatus.Sleep && move.Id is not ("snore" or "sleeptalk") ? "休眠" :
                hero.Build.Status == MajorStatus.Freeze && !move.Base.Flags.Contains("defrost") ? "冰冻" : "";
            if (itemLocked) hue = new("8293a7");
            Plate(x, 613, 142, 77, skill.Cast?.Slot == j ? hue.Darkened(.6f) : Ink);
            Box(x + 5, 613, 132, 4, hue);
            Plate(x + 10, 629, 36, 40, hue);
            Text("QERF"[j].ToString(), x + 28, 657, 22, Ink, true);
            if (move.ZPowered) Box(x + 5, 613, 132, 4, Gold);
            FitText((move.ZPowered && PowerName(move.Id) == null ? "Z " : "") + MoveName(move), x + 53, 646, move.ZPowered || hero.IsDynamaxed ? 14 : 19, 87, move.ZPowered ? Gold : itemLocked ? hue : Colors.White);
            if (locked.Length > 0) { Text(locked, x + 55, 671, 14, Main.Sides[1]); continue; }
            if (cd == 0) Text((move.ZPowered ? "Z · " : "") + $"{type}  {category}" + (move.Priority > 0 ? $" +{move.Priority}" : ""), x + 55, 671, 13, hue);
            if (cd > 0)
            {
                Plate(x + 6, 623, 44, 54, new("101727ab"));
                DrawArc(new(x + 28, 649), 18, -1.57f, -1.57f + Mathf.Tau * Mathf.Min(1, cd / (float)(60 * (move.ZPowered ? skill.OriginalMoves[slot] : move).CooldownSec)), 42, hue, 3, true);
                Text($"{cd / 60f:F1}s", x + 55, 672, 17, hue);
            }
        }
        Bar(426, 591, 430, 7, Game.LocalMotion.Stamina / (float)PokemonEntity.MaxStamina, Gold);
        Text("耐力", 386, 601, 14, Colors.White, true, true);
        Text(Game.LocalMotion.CooldownRemaining > 0 ? $"{Game.LocalMotion.CooldownRemaining / 60f:F1}s" : "闪避", 894, 601, 14, Colors.White, true, true);
    }
    public override void _Draw()
    {
        if (Game.Fighters.Length == 0) return;
        if (Game.Preview) { TeamPreview(); return; }
        DrawFinisher();
        foreach (var fx in _effects)
        {
            Vector2 a = Screen(fx.From), b = Screen(fx.To);
            float t = fx.Age / fx.Life;
            var color = fx.Color with { A = 1 - t };
            if (fx.Action == "text") Text(fx.Message, b.X + (fx.Message == "防反！" ? -28 : 23), Mathf.Max(160, b.Y - 96 - t * 53), 27, color, true, true);
            if (fx.Action == "orb")
            {
                DrawCircle(b, 19, color with { A = .25f });
                DrawCircle(b, 12, color);
                DrawCircle(b, 7, Colors.White);
            }
            if (fx.Action == "slash")
            {
                var center = b;
                for (int j = -1; j <= 1; j++)
                {
                    var offset = new Vector2(j * 18, 0);
                    var sweep = new Vector2(40, -57);
                    DrawLine(center + offset - sweep, center + offset + sweep, color, 8 * (1 - t), true);
                    DrawLine(center + offset - sweep, center + offset + sweep, Colors.White, 2 * (1 - t), true);
                }
            }
            if (fx.Action is "blink" or "bolt")
            {
                var from = a;
                for (int k = 1; k <= 12; k++)
                {
                    var to = a.Lerp(b, k / 12f) + Vector2.Up * (fx.Action == "bolt" ? Mathf.Sin(k * 7.7f) * 11 : 0);
                    DrawLine(from, to, color, 9 * (1 - t), true);
                    DrawLine(from, to, Colors.White with { A = 1 - t }, 2, true);
                    from = to;
                }
            }
        }
        if (Game.World.Doubles) DoublesStatus(); else { Status(0); Status(1); }
        Skills();
        if (Game.Lab != null) { SandboxHud(Game.Lab); return; }
        TeamBar(); FieldStatus();
        Plate(556, 24, 168, 72, Ink);
        Text(Game.Field.Name + "  ·  " + Game.Field.PhaseLabel, 640, 49, 15, Gold, true);
        long seconds = Game.World.ActiveTicks / 60;
        Text($"{seconds / 60:00}:{seconds % 60:00}", 640, 83, 27, Colors.White, true);
        Text(Game.Watching ? "WASD  平移    滚轮  缩放" : "WASD  移动      Shift  冲刺", 32, 652, 16, Colors.White, outline: true);
        Text(Game.Watching ? "Home  跟随    M  静音" : "Space  跳跃      右键  闪避", 32, 680, 16, Colors.White, outline: true);
        BattleBag(); GimmickBar();
        Text(Game.Watching ? "空格 暂停   Tab 倍速   Esc 退出" : Game.Online ? "M 静音    V 景深    Esc 离开" : "N 昼夜    V 景深    Esc 暂停", 32, 706, 15, Frost, outline: true);
        if (Game.Watching) Text(Game.ReplayLabel, 640, 18, 13, Gold, true, true);
        if (Game.Online && !Game.Finished) Text($"UDP   {Game.Rtt} ms", 640, 18, 13, Frost, true, true);
        if (Game.Stats) Text($"{Engine.GetFramesPerSecond():F0} FPS   F8", 508, 52, 16, Frost, true, true);
        if (Game.Frozen && !Game.Watching || Game.Finished)
        {
            Box(0, 0, 1280, 720, new("09152a88"));
            Plate(420, 285, 440, 150, Ink);
            Text(Game.Finished ? Game.World.Winner is null ? "平局" : Game.World.Winner == (Game.LocalSide & 1) ? "对战胜利" : "对战失利" : "暂停中", 640, 353, 38, Gold, true);
            Text(Game.Watching ? "Enter   返回录像列表" : Game.Online ? Game.OnlineResult : Game.Finished ? "Enter   再战一局" : "Esc   继续对战       Enter   重新开始", 640, 401, 18, Frost, true);
        }
    }
}
