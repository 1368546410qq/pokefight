using System;
using Godot;

namespace PokeFight.Client;

internal partial class BattleHud
{
    internal static Rect2 LabButton(LabAction action) => action switch
    {
        LabAction.Exit => new(1043, 636, 202, 45),
        LabAction.Reload => new(34, 636, 198, 45),
        >= LabAction.Q => new(344 + (action - LabAction.Q) * 150, 613, 142, 77),
        LabAction.Pause => new(37, 499, 92, 36),
        LabAction.Step => new(135, 499, 92, 36),
        LabAction.Reset => new(37, 543, 190, 36),
        _ => new(37, 180 + (int)action * 35, 190, 30)
    };

    private void LabControl(LabAction action, string label, bool primary = false)
    {
        var r = LabButton(action);
        bool over = r.HasPoint(GetViewport().GetMousePosition());
        var tint = primary ? Main.Sides[0] : new Color("263f59");
        Plate(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y, over ? tint.Lightened(.2f) : tint);
        FitText(label, r.Position.X + 12, r.GetCenter().Y + 6, 16, r.Size.X - 24, primary ? Ink : Frost);
    }

    private void SandboxHud(SkillLab lab)
    {
        var w = Game.World;
        var hero = w.Units[0];
        var skill = hero.Skills;
        var move = skill.Moves[lab.Selected];
        var cast = skill.Cast;
        var wheel = cast?.Wheel.Shape ?? move.Targeting;
        var aqua = Main.Sides[0];
        var muted = new Color("9cb6cc");
        Plate(482, 25, 316, 84, Ink);
        string state = Game.Finished ? "倒下 · 回车重置" : Game.Frozen ? "已暂停" : "运行中";
        Text($"技能沙盒    /    {state}", 640, 59, 21, Game.Frozen || Game.Finished ? Gold : aqua, true);
        Text($"第 {w.ActiveTicks} 帧     ·     {Main.Point(hero).DistanceTo(Main.Point(w.Units[1])):F2} m", 640, 88, 16, Frost, true);
        Plate(24, 133, 216, 461, Ink);
        Text("测试配置", 38, 165, 19, aqua);
        Text("点击切换", 155, 164, 14, muted);
        LabControl(LabAction.Player, "我方    " + SpeciesName(hero));
        LabControl(LabAction.Target, "陪练    " + SpeciesName(w.Units[1]));
        LabControl(LabAction.Response, "反击    " + MoveDisplayName(w.Units[1].Skills.Moves[0]));
        LabControl(LabAction.Weather, "天气    " + Main.Skies[(int)w.Weather]);
        LabControl(LabAction.Terrain, "场地    " + Main.Grounds[(int)w.Terrain]);
        LabControl(LabAction.Map, "地图    " + Game.Field.Name);
        LabControl(LabAction.Time, "时段    " + Game.Field.TimeLabel);
        LabControl(LabAction.Cooldowns, lab.Free ? "C    无冷却   ·   开" : "C    无冷却   ·   关", lab.Free);
        LabControl(LabAction.Retaliate, lab.Respond ? "G    等待反击" : "G    陪练出招");
        LabControl(LabAction.Pause, Game.Frozen ? "P  继续" : "P  暂停");
        LabControl(LabAction.Step, ".  单帧");
        LabControl(LabAction.Reset, "Enter    重置战斗");
        LabControl(LabAction.Reload, "F5    重载精修数据");
        LabControl(LabAction.Exit, "Esc    返回选队");
        Text("点击技能卡换招    ·    Q E R F 施放    ·    WASD 移动    ·    鼠标瞄准", 640, 559, 16, Frost, true, true);
        if (lab.Notice.Length > 0 && lab.NoticeUntil >= w.ActiveTicks)
        {
            Plate(296, 122, 690, 37, Ink);
            FitText(lab.Notice, 313, 147, 16, 656, Gold);
        }

        Plate(1007, 133, 249, 461, Ink);
        Text($"{"QERF"[lab.Selected]}   /   {(lab.Data.CustomMoves.Contains(move.Id) ? "精修" : "兜底")}", 1024, 164, 18, aqua);
        Text($"总伤害  {lab.Damage}", 1235 - _font.GetStringSize($"总伤害  {lab.Damage}", fontSize: 15).X, 163, 15, Gold);
        FitText(MoveDisplayName(move) + "  " + move.Id, 1024, 197, 19, 212, Colors.White);
        var look = Look(move);
        FitText($"第 {look.Batch} 批   #{look.Rank}   {look.Kind}   ·   顿帧 {look.Hold * 1000:0} ms",
            1010, 614, 15, 243, look.Hue);
        string vfxHint = lab.Data.Zh.MoveVfx(move.Id);
        if (vfxHint.Length > 0 && new Rect2(1010, 175, 244, 52).HasPoint(GetViewport().GetMousePosition()))
        {
            Plate(430, 170, 565, 92, Ink);
            Text($"{MoveDisplayName(move)}  ·  特效与打击感说明", 448, 198, 15, aqua);
            FitText(vfxHint.Length > 60 ? vfxHint[..60] : vfxHint, 448, 224, 13, 530, Frost);
            if (vfxHint.Length > 60) FitText(vfxHint[60..], 448, 246, 13, 530, Frost);
        }
        FitText(move.Realtime.Archetype + "   /   " + move.Realtime.Verticality.HitLayer, 1024, 221, 15, 215, muted);
        Text(wheel.Mode, 1024, 246, 16, Frost);
        FitText($"射程 {wheel.Range:0.##} m    半径 {wheel.Radius:0.##} m", 1024, 270, 15, 214, Frost);
        FitText($"蓄力 {move.ChargeTimeSec:0.###} s     CD {move.CooldownSec:0.###} s", 1024, 295, 15, 214, Frost);
        string phase = cast == null ? "待机" : skill.CounterTicks > 0 ? "警戒" : cast.Released ? "释放后" : "蓄力中";
        Text(phase, 1024, 331, 17, Gold);
        Text(cast == null ? $"冷却 {skill.Cooldown(lab.Selected)} 帧" : $"{cast.Elapsed} 帧 / 蓄力 {cast.ChargeTicks}", 1100, 331, 15, Frost);
        var timeline = move.Realtime.Timeline;
        float duration = Math.Max(1, (float)timeline[^1].GetProperty("atSec").GetDouble() * 60);
        float progress = cast == null ? 0 : cast.Released
            ? (float)move.ChargeTimeSec * 60 + cast.Elapsed - cast.ChargeTicks
            : (float)move.ChargeTimeSec * 60 * cast.Elapsed / cast.ChargeTicks;
        Bar(1025, 346, 211, 7, Math.Clamp(progress / duration, 0, 1), aqua);
        foreach (var step in timeline)
        {
            float x = (float)step.GetProperty("atSec").GetDouble() * 60 / duration;
            Box(1024 + 211 * x, 342, 3, 15, Gold);
        }
        Text("配置时间轴   /   秒", 1024, 381, 14, muted);
        if (new Rect2(1010, 338, 244, 54).HasPoint(GetViewport().GetMousePosition()))
        {
            int rows = Math.Min(12, timeline.Length);
            Plate(703, 180, 296, 53 + rows * 26, Ink);
            Text("配置时间   /   动作", 722, 212, 16, aqua);
            for (int i = 0; i < rows; i++)
            {
                var step = timeline[i];
                int line = 240 + i * 26;
                FitText($"{step.GetProperty("atSec").GetDouble():0.###} s", 722, line, 15, 77, Gold);
                FitText(step.GetProperty("action").GetString()!, 806, line, 15, 175, Frost);
            }
            if (rows < timeline.Length) Text($"前 {rows} 项", 918, 212, 14, muted);
        }
        Text($"{duration / 60:0.##}", 1193, 381, 14, Gold);
        Box(1024, 398, 213, 1, new("364e66"));
        Text("事件记录", 1024, 427, 18, aqua);
        Text("帧   /   动作", 1156, 426, 14, muted);
        int y = 458;
        if (lab.Events.Count == 0) Text("等待施法…", 1024, y, 16, muted);
        foreach (var ev in lab.Events)
        {
            FitText(ev.Frame.ToString(), 1024, y, 14, 55, Main.Sides[ev.Side]);
            FitText(ev.Message, 1085, y, 15, 154, Frost);
            y += 27;
        }
    }
}
