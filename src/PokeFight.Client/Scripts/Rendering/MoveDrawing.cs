using Godot;
using System;

namespace PokeFight.Client;

internal partial class BattleHud
{
    private static Vector2 Radial(float angle, float radius) => Vector2.FromAngle(angle) * radius;

    private void Stamp(MoveLook look, Vector2 p, float size, float opacity)
    {
        if (look.Image is { } image)
        {
            var scaled = image.GetSize() * (size / Mathf.Max(image.GetWidth(), image.GetHeight()));
            DrawTextureRect(image, new Rect2(p - scaled / 2, scaled), false, Colors.White with { A = opacity });
        }
        else
        {
            DrawCircle(p, size * .23f, look.Hue with { A = opacity });
            DrawCircle(p, size * .11f, Colors.White with { A = opacity });
        }
    }

    private void Ray(Vector2 start, Vector2 end, Color hue, float width)
    {
        DrawLine(start, end, hue with { A = hue.A * .16f }, width * 2, true);
        DrawLine(start, end, hue, width, true);
        DrawLine(start, end, Colors.White with { A = hue.A * .85f }, width * .33f, true);
    }

    private void DrawAimAssist()
    {
        if (Game.Preview || Game.Watching || Game.Finished) return;
        var target = Game.AimControls.CurrentAssistTarget;
        if (target == null || target.Hp <= 0 || target.Skills.Vanished) return;
        int idx = -1;
        for (int i = 0; i < Game.World.Units.Count; i++)
            if (Game.World.Units[i] == target) { idx = i; break; }
        if (idx < 0) return;
        var center = Screen(Game.DisplayPoint(idx) + Vector3.Up * (target.IsDynamaxed ? 2.1f : 1.0f));
        bool locked = Game.AimControls.AssistMode == AimAssistMode.Lock;
        float pulse = 1f + 0.08f * Mathf.Sin(Game.World.ActiveTicks * 0.14f);
        float half = (target.IsDynamaxed ? 62f : 38f) * pulse;
        Color ink = locked ? Gold : Main.Sides[0];
        ink.A = locked ? 0.95f : 0.72f;
        float arm = locked ? 14f : 10f;
        float w = locked ? 3f : 2f;
        for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            {
                var corner = center + new Vector2(sx * half, sy * half);
                DrawLine(corner, corner + new Vector2(-sx * arm, 0), ink, w, true);
                DrawLine(corner, corner + new Vector2(0, -sy * arm), ink, w, true);
            }
        if (locked)
        {
            DrawArc(center, half * 0.72f, 0, Mathf.Tau, 32, ink with { A = .26f }, 1.5f, true);
            Text("LOCK", center.X, center.Y + half + 16, 11, Gold, true, true);
        }
    }

    private void DrawMoves()
    {
        if (_toggle > 0) Text(Game.Reduced ? "F7   减弱震动与闪光" : "F7   标准特效", 640, 550, 17, Frost, true, true);
        for (int i = 0; i < Game.World.Units.Count; i++)
        {
            var unit = Game.World.Units[i];
            if (unit.Skills.Cast is not { Released: false } cast || unit.Hp == 0) continue;
            var look = Look(cast.Move);
            float t = Mathf.Min(1, cast.Elapsed / (float)Math.Max(1, cast.ChargeTicks));
            var center = Screen(Game.DisplayPoint(i) + Vector3.Up);
            var foot = Screen(Game.DisplayPoint(i) + Vector3.Up * .08f);
            // Preset-aware telegraph aura
            bool isMelee = cast.Move.Realtime.Archetype == "melee_strike";
            if (isMelee)
            {
                DrawArc(foot, 34 + (1 - t) * 18, 0, Mathf.Tau, 32, look.Hue with { A = .35f + .45f * t }, 2.5f, true);
                var wheel = cast.Wheel;
                var dirTip = Screen(Game.DisplayPoint(i) + new Vector3((float)wheel.X, 0.08f, (float)wheel.Z) * (1.5f + t * 1.1f));
                DrawLine(foot, dirTip, look.Hue with { A = .55f * t }, 3f, true);
            }
            else if (look.Kind is "bolt")
            {
                for (int k = 0; k < 4; k++)
                {
                    float ang = k * Mathf.Pi / 2 + t * 8;
                    var p1 = center + Radial(ang, 36 + (1 - t) * 14);
                    var p2 = center + Radial(ang + .5f, 18);
                    DrawLine(p1, p2, look.Hue with { A = .75f * t }, 2f, true);
                }
            }
            else if (look.Kind is "flare")
            {
                for (int k = 0; k < 6; k++)
                {
                    float ph = (t * 2.1f + k * .17f) % 1;
                    var ember = foot + Radial(k * 1.05f + t * 3, 28 * (1 - ph * .4f)) + Vector2.Up * (ph * 62);
                    DrawCircle(ember, 4 + 3 * (1 - ph), look.Hue with { A = (1 - ph) * .85f });
                }
            }
            else if (look.Kind is "frost")
            {
                for (int k = 0; k < 4; k++)
                {
                    float ang = k * Mathf.Pi / 2 + t * 4;
                    var shard = center + Radial(ang, 40 - t * 12);
                    DrawColoredPolygon([shard + Vector2.Up * 6, shard + Vector2.Right * 4, shard + Vector2.Down * 6, shard + Vector2.Left * 4], look.Hue with { A = .75f });
                }
            }
            else if (look.Kind is "guard" or "prism")
            {
                DrawArc(center, 44, 0, Mathf.Tau, 6, look.Hue with { A = .45f + .4f * t }, 3f, true);
            }
            for (int k = 0; k < 9; k++)
            {
                float phase = (t * 1.6f + k * .17f) % 1;
                var delta = Radial(k * 2.4f + t * 2, 64 - phase * 50);
                DrawLine(center + delta, center + delta * .84f, look.Hue with { A = phase }, 2.6f, true);
            }
            DrawArc(center, 33, -1.57f, t * Mathf.Tau - 1.57f, 42, look.Hue with { A = .65f }, 2, true);
        }
        foreach (var cue in _cues)
        {
            if (!cue.Started) continue;
            if (cue.Phase == "lunge") DrawLunge(cue);
            if (cue.Phase == "release") DrawRelease(cue);
            if (cue.Phase == "trail") Stamp(cue.Look, Screen(cue.To), 38 - cue.Age * 130, 1 - cue.Age / cue.Life);
        }
        foreach (var cue in _cues)
            if (cue.Started && cue.Phase is "impact" or "heal") DrawContact(cue);
    }

    private void DrawLunge(Cue cue)
    {
        var a = Screen(cue.From);
        var b = Screen(cue.To);
        float t = cue.Age / cue.Life;
        float alpha = (1 - t) * (Game.Reduced ? .38f : .78f);
        var dir = a.DistanceSquaredTo(b) > 1 ? a.DirectionTo(b) : Vector2.Right;
        var normal = dir.Orthogonal();
        for (int i = 0; i < 3; i++)
        {
            float u = i * 0.34f + 0.08f;
            var p = a.Lerp(b, u);
            float rad = 16 + i * 5;
            DrawCircle(p, rad, cue.Look.Hue with { A = alpha * (0.2f + i * 0.12f) });
            DrawArc(p, rad, 0, Mathf.Tau, 18, Colors.White with { A = alpha * 0.45f }, 1.5f, true);
        }
        for (int side = -1; side <= 1; side++)
        {
            var offset = normal * (side * 16);
            DrawLine(a + offset, b + offset, cue.Look.Hue with { A = alpha * 0.65f }, side == 0 ? 4f : 2f, true);
        }
    }

    private void DrawContact(Cue cue)
    {
        var center = Screen(cue.To);
        var hit = cue.Hit;
        bool heal = cue.Phase == "heal";
        float age = cue.Age, t = age / cue.Life;
        float burst = Mathf.Min(1, age / .25f);
        if (!heal && burst < 1)
        {
            float comboBoost = hit.Count > 1 ? 0.78f + hit.Strike * 0.08f : 1f;
            float superBoost = hit.Effectiveness > 1 ? 1.24f : hit.Effectiveness < 1 ? 0.78f : 1f;
            float scale = cue.Look.Strength * (hit.Critical ? 1.35f : 1) * comboBoost * superBoost;
            float alpha = (1 - burst) * (Game.Reduced ? .48f : 1);
            Color hue = (hit.Critical ? Gold : hit.Effectiveness > 1 ? new Color("ff654d") : cue.Look.Hue) with { A = alpha };
            DrawArc(center, (9 + burst * 48) * scale, 0, Mathf.Tau, 36, hue, hit.Effectiveness > 1 ? 4.2f : 3f, true);
            if (hit.Effectiveness > 1)
                DrawArc(center, (18 + burst * 72) * scale, 0, Mathf.Tau, 40, Gold with { A = alpha * .8f }, 2.4f, true);
            DrawCircle(center, 25 * (1 - burst) * scale, Colors.White with { A = alpha * .72f });
            if (hit.Critical && burst < 0.7f)
            {
                float star = (1 - burst / 0.7f) * 68f * scale;
                Ray(center - Vector2.Right * star, center + Vector2.Right * star, Gold with { A = alpha }, 5f);
                Ray(center - Vector2.Up * star, center + Vector2.Up * star, Gold with { A = alpha }, 5f);
            }
            int sparks = hit.Critical ? 18 : hit.Effectiveness > 1 ? 14 : 10;
            for (int i = 0; i < sparks; i++)
            {
                var axis = Radial(i * Mathf.Tau / sparks + hit.Strike * .74f, scale * (i % 2 == 0 ? 1 : .62f));
                var side = axis.Orthogonal() * (1 - burst) * 7.5f;
                var root = center + axis * (burst * 84);
                var tip = root + axis * ((1 - burst) * 66);
                if (burst < .98f) DrawColoredPolygon([root + side, tip, root - side], hue);
                DrawLine(root, tip, Colors.White with { A = alpha }, 1.8f, true);
            }
        }
        int lane = hit.Strike % 3;
        float x = Mathf.Clamp(center.X + (hit.Count > 1 ? (lane - 1) * 74 : 25), 46, 1234);
        float y = Mathf.Max(172, center.Y - 69 - 98 * t - lane * 15 - 28 * (hit.Strike / 3));
        int size = heal ? 24 : hit.Effectiveness > 1 ? 34 : hit.Effectiveness < 1 ? 19 : 26;
        size += (int)(Mathf.Max(0, 1 - t * 6) * 9);
        Color ink = heal ? new("61ffad") : hit.Effectiveness > 1 ? new("ff5549") : hit.Effectiveness < 1 ? new("b2bbc4") : Colors.White;
        float fade = Mathf.Min(1, (1 - t) * 3);
        Text((heal ? "+" : "−") + cue.Amount, x, y, size, ink with { A = fade }, true, true);
        string label = (hit.Critical ? "暴击 " : "") + (hit.Count > 1 ? $"×{hit.Strike + 1}" : "");
        if (label.Length > 0) Text(label, x, y - size, 15, Gold with { A = fade }, true, true);
    }

    private void DrawRelease(Cue cue)
    {
        var look = cue.Look;
        var a = Screen(cue.From);
        var b = Screen(cue.To);
        float t = cue.Age / cue.Life;
        float alpha = Mathf.Min(1, (1 - t) * 1.65f) * (Game.Reduced ? .6f : .93f);
        var color = look.Hue with { A = alpha };
        float s = .68f + look.Strength * .34f;
        var dir = a.DistanceSquaredTo(b) > 1 ? a.DirectionTo(b) : Vector2.Right;
        var normal = dir.Orthogonal();
        float speed = 1 - (1 - t) * (1 - t);
        void Ring(Vector2 p, float r, float width = 2) => DrawArc(p, r, 0, Mathf.Tau, 48, color, width, true);
        if (cue.Radius > 0)
        {
            // Project the actual ground circle so its screen size also follows replay zoom.
            float radius = cue.Radius * speed;
            var ground = cue.From - Vector3.Up * .9f;
            var previous = Screen(ground + Vector3.Right * radius);
            for (int i = 1; i <= 48; i++)
            {
                var offset = Radial(i * Mathf.Tau / 48, radius);
                var point = Screen(ground + new Vector3(offset.X, 0, offset.Y));
                DrawLine(previous, point, color, 3.5f, true);
                if (i % 4 == 0) Stamp(look, point, 35 * s, alpha * .72f);
                previous = point;
            }
            if (look.Kind is "flare" or "torrent" or "frost" or "beam" or "bolt" or "meteor" or "mist" or "drain") return;
        }
        switch (look.Kind)
        {
            case "exchange":
                for (int i = 0; i < 2; i++)
                {
                    float u = i == 0 ? speed : 1 - speed;
                    var p = a.Lerp(b, u) + normal * ((i == 0 ? 1 : -1) * 46 * Mathf.Sin(u * Mathf.Pi));
                    Ring(p, 20, 3);
                    Stamp(look, p, 34, alpha);
                }
                break;
            case "gaze":
                float open = Mathf.Sin(t * Mathf.Pi);
                var eye = b + Vector2.Up * 47;
                for (int i = 0; i < 2; i++)
                {
                    var last = eye + Vector2.Left * 42;
                    for (int j = 1; j <= 12; j++)
                    {
                        var next = eye + new Vector2(7 * j - 42, (i == 0 ? 1 : -1) * 24 * open * Mathf.Sin(j * Mathf.Pi / 12));
                        DrawLine(last, next, color, 4, true);
                        last = next;
                    }
                }
                Stamp(look, eye, 42 * open, alpha);
                break;
            case "mist":
                for (int i = 0; i < 13; i++)
                {
                    var p = b + Radial(i * 2.4f + t, (15 + speed * 61) * (i % 4 + 1) * .25f) + Vector2.Up * t * 45;
                    DrawCircle(p, 16 + 15 * t, color with { A = alpha * .23f });
                    Stamp(look, p, 46, alpha * .62f);
                }
                break;
            case "bind":
                for (int i = 0; i < 3; i++)
                {
                    var last = b;
                    for (int j = 0; j <= 30; j++)
                    {
                        float angle = j * Mathf.Tau / 30 + t * 6;
                        var p = b + new Vector2(Mathf.Cos(angle) * (70 - speed * 40), Mathf.Sin(angle) * 13 + (i - 1) * 21);
                        if (j > 0) Ray(last, p, color, 3);
                        last = p;
                    }
                    Stamp(look, last, 26, alpha);
                }
                break;
            case "barrage":
                for (int i = 0; i < look.Beats; i++)
                {
                    float u = Mathf.Clamp(t * 2.7f - i * .15f, 0, 1);
                    var p = a.Lerp(b, u) + normal * (Mathf.Sin(u * Mathf.Pi) * (i - look.Beats * .5f) * 24);
                    Ray(p - dir * 39, p, color, 4);
                    Stamp(look, p, 34, alpha);
                }
                break;
            case "vortex":
                for (int i = 0; i < 7; i++)
                {
                    float radius = 14 + 9 * i;
                    float angle = i * 1.45f + t * 14;
                    var p = b + Vector2.Down * (i - 3) * 7;
                    DrawArc(p, radius, angle, angle + 3.1f, 30, color, 4, true);
                    Stamp(look, p + Radial(angle, radius), 23, alpha);
                }
                break;
            case "bolt":
                for (int branch = 0; branch < 2; branch++)
                {
                    var start = a;
                    for (int i = 1; i <= 14; i++)
                    {
                        float noise = Mathf.Sin(i * 2.61f + i * i * .73f + branch * 3 + (int)(t * 6) * 1.8f);
                        var end = a.Lerp(b, i / 14f) + normal * (i == 14 ? 0 : noise * (branch == 0 ? 19 : 31));
                        Ray(start, end, color, branch == 0 ? 7 * s : 2);
                        if (i % 4 == 0) DrawLine(end, end + dir * 12 + normal * noise * 36, color, 2, true);
                        start = end;
                    }
                }
                Stamp(look, b, 62, alpha);
                break;
            case "beam": case "flare": case "torrent": case "frost":
                Ray(a, b, color, (look.Kind == "beam" ? 20 : 10) * (1 - t * .8f) * s);
                for (int i = 0; i < 14; i++)
                {
                    float u = (i / 14f + t * .9f) % 1;
                    var p = a.Lerp(b, u);
                    float spread = Mathf.Sin(i * 11.7f + t * 5) * (6 + u * 19);
                    if (look.Kind == "flare")
                    {
                        p += normal * spread + Vector2.Up * (t * 34);
                        DrawCircle(p, 6 + u * 14, color with { A = alpha * .42f });
                        DrawCircle(p, 4 + u * 7, Gold with { A = alpha });
                        var tail = p - dir * (23 + u * 35) + Vector2.Up * (i % 3 * 13);
                        DrawColoredPolygon([p + normal * (6 + 8 * u), tail, p - normal * (6 + 8 * u)], color);
                        if (i % 3 == 0) Stamp(look, p, 39, alpha);
                    }
                    else if (look.Kind == "torrent")
                    {
                        p += normal * Mathf.Sin(u * 17 - t * 12) * 16;
                        Ray(p - dir * 18, p + dir * 9, color, 11);
                        DrawCircle(p + normal * spread, 4, Colors.White with { A = alpha });
                    }
                    else if (look.Kind == "frost")
                    {
                        p += normal * spread;
                        DrawColoredPolygon([p + dir * 21, p + normal * 6, p - dir * 15, p - normal * 6], color);
                        DrawLine(p, p + dir * 17, Colors.White with { A = alpha }, 2);
                    }
                    else DrawLine(p + normal * spread, p + normal * spread + dir * 19, color, 2, true);
                }
                Stamp(look, b, 68 * s, alpha);
                break;
            case "claw": case "cleave":
                for (int i = 0; i < (look.Kind == "claw" ? 3 : 2); i++)
                {
                    var cut = new Vector2(i == 1 && look.Kind == "cleave" ? -43 : 43, -52) * s;
                    var p = b + new Vector2((i - 1) * 13, 0);
                    Ray(p - cut * (1 - speed), p + cut * (.35f + speed), color, 9 * (1 - .65f * t));
                }
                Stamp(look, b, 102 * s, alpha);
                break;
            case "bite":
                float gap = Mathf.Abs(.29f - t) * 68;
                for (int i = -2; i <= 2; i++)
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        var p = b + new Vector2(i * 17, sign * (17 + gap - i * i * 1.9f));
                        DrawColoredPolygon([p + Vector2.Left * 8, p + Vector2.Right * 8, p - Vector2.Down * sign * 22], color);
                    }
                Stamp(look, b + Vector2.Up * gap, 100, alpha);
                break;
            case "strike": case "flurry":
                for (int i = 0; i < look.Beats; i++)
                {
                    float progress = Mathf.Clamp(t * 2 - i / (float)look.Beats, 0, 1);
                    if (progress <= 0) continue;
                    var p = b + normal * (i == 0 ? 0 : i % 2 == 0 ? 23 : -23) - dir * (1 - progress) * 39;
                    Ray(p - dir * 42, p, color, 6);
                    Stamp(look, p, 66 * s, alpha);
                }
                break;
            case "meteor":
                for (int i = 0; i < look.Beats; i++)
                {
                    float step = Mathf.Clamp(t * 2.7f - i * .18f, 0, 1);
                    var p = b + Vector2.Right * (i - (look.Beats - 1) * .5f) * 39;
                    var tail = new Vector2(55, -140);
                    var head = p + tail * (1 - step);
                    Ray(head + tail * .48f, head, color, 13 * s);
                    Stamp(look, head, 62 * s, alpha);
                }
                break;
            case "rift": case "nova": case "field":
                for (int i = 0; i < 12; i++)
                {
                    var delta = Radial(i * .524f, (42 + speed * 145) * s);
                    delta.Y *= .56f;
                    var p = b + delta;
                    var mid = b + delta * .64f + delta.Orthogonal() * (i % 2 == 0 ? .1f : -.1f);
                    if (look.Kind == "rift") { Ray(b, mid, color, 4); Ray(mid, p, color, 4); }
                    else DrawLine(p, b + delta * .72f, color, 4, true);
                    Stamp(look, p + Vector2.Up * Mathf.Sin(t * Mathf.Pi) * 32, 32 * s, alpha);
                }
                if (look.Kind != "rift") Ring(b, (25 + 118 * speed) * s, 4);
                break;
            case "guard": case "prism":
                for (int i = 0; i < 6; i++)
                {
                    float start = i * Mathf.Pi / 3 + t * .7f;
                    var p = b + Radial(start, 55 * s);
                    var q = b + Radial(start + Mathf.Pi / 3, 55 * s);
                    Ray(p, q, color, 4);
                    DrawColoredPolygon([b, p, q], color with { A = alpha * .18f });
                    if (look.Kind == "prism") DrawLine(b, p, color, 2, true);
                }
                Stamp(look, b + Vector2.Up * 28, 46, alpha);
                break;
            case "voice": case "pulse": case "wind":
                for (int i = 0; i < 4; i++)
                {
                    float u = (i * .25f + t) % 1;
                    var p = a.Lerp(b, u);
                    if (look.Kind == "wind")
                    {
                        float angle = u * 9;
                        DrawArc(p, 12 + 53 * u, angle, angle + 4.4f, 28, color, 4, true);
                        Stamp(look, p + Radial(angle, 12 + 53 * u), 27, alpha);
                    }
                    else if (look.Kind == "voice") DrawArc(p, 14 + 58 * u, dir.Angle() - 1.2f, dir.Angle() + 1.2f, 30, color, 5, true);
                    else Ring(p, 17 + 37 * u, 4);
                }
                break;
            case "trap": case "spores": case "hex": case "aura": case "heal":
                for (int i = 0; i < 9; i++)
                {
                    float u = (i * .31f + t) % 1;
                    var p = b + Radial(i * 2.4f + (look.Kind == "trap" ? 0 : t * 3), 27 + i * 4);
                    if (look.Kind == "trap") p.Y = b.Y + 32 + (p.Y - b.Y) * .4f;
                    else if (look.Kind == "spores") p.Y += u * 92 - 66;
                    else if (look.Kind == "hex") p = p.Lerp(b, t);
                    else p.Y -= 55 * u;
                    if (look.Kind == "heal" && i % 2 == 0)
                    {
                        var green = new Color("61ffad") with { A = alpha };
                        DrawLine(p - Vector2.Right * 7, p + Vector2.Right * 7, green, 4);
                        DrawLine(p - Vector2.Up * 7, p + Vector2.Up * 7, green, 4);
                    }
                    else Stamp(look, p, 22 + 15 * u, alpha * Mathf.Sin(u * Mathf.Pi));
                }
                if (look.Kind == "aura") Ring(b, 24 + speed * 38);
                break;
            case "drain":
                for (int i = 0; i < 8; i++)
                {
                    float u = Mathf.Clamp(t * 1.8f - i * .1f, 0, 1);
                    var p = b.Lerp(a, u) + normal * Mathf.Sin(u * Mathf.Pi) * (i - 4) * 12;
                    DrawCircle(p, 5, color);
                    DrawCircle(p, 2, Colors.White with { A = alpha });
                }
                break;
            case "orb":
            default:
                var ball = a.Lerp(b, Mathf.Min(1, t * 4));
                DrawCircle(ball, 30 * s, color with { A = alpha * .28f });
                Ring(ball, 23 * s, 3);
                Stamp(look, ball, 55 * s, alpha);
                break;
        }
    }
}
