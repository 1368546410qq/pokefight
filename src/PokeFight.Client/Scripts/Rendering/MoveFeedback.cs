using Godot;
using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Data;
using System.Collections.Generic;
using System.Text.Json;

namespace PokeFight.Client;

public partial class Main
{
    internal bool Reduced;
    internal DataRegistry CurrentData => Lab?.Data ?? _data;
    internal Texture2D? EffectImage(string id) => _assets.ImageFor("fx", id);
    private readonly BattleSounds _sounds = new();
    internal void Sound(string cue, float pitch, float volume)
    {
        if (!_muted && DisplayServer.GetName() != "headless") _sounds.Play(this, cue, pitch, volume);
    }
    internal void Silence() => _sounds.Stop();
}

internal sealed record MoveLook(string Kind, Texture2D? Image, Color Hue, float Strength, int Beats,
    float Duration, float Shake, float Hold, int Batch, int Rank)
{
    public static MoveLook Read(Main game, CompiledMoveDef move)
    {
        var v = move.Realtime.Vfx;
        string Field(string name) => v.TryGetProperty(name, out var f) && f.ValueKind == JsonValueKind.String ? f.GetString()! : "";
        float Value(string name, float fallback, float min, float max) =>
            v.TryGetProperty(name, out var n) && n.ValueKind == JsonValueKind.Number && n.TryGetSingle(out var x) && float.IsFinite(x)
                ? Mathf.Clamp(x, min, max) : fallback;
        var tint = Color.FromString(Field("dynamicLightColor"), BattleHud.Element(move.Base.Type).Tint);
        return new(Field("preset"), game.EffectImage(Field("texture")), tint, Value("intensity", 1, .1f, 2),
            (int)Value("beats", 1, 1, 10), Value("durationFrames", 22, 6, 120) / 60,
            Value("cameraShake", .2f, 0, 1), Value("hitstopSec", .03f, 0, .05f),
            (int)Value("batch", 0, 1, 3), (int)Value("rank", 0, 1, 100000));
    }
}

internal partial class BattleHud
{
    private sealed record Cue(MoveLook Look, string Phase, Vector3 From, Vector3 To, float Life,
        int Slot, int Amount = 0, HitDetail Hit = default, PokemonEntity? Victim = null, float Radius = 0)
    {
        public float Age;
        public bool Started;
    }
    private readonly List<Cue> _cues = [];
    private readonly Dictionary<string, MoveLook> _looks = [];
    private DataRegistry? _source;
    private float _shake, _phase, _toggle;
    internal MoveLook Look(CompiledMoveDef move)
    {
        if (Game.CurrentData != _source) { _looks.Clear(); _source = Game.CurrentData; }
        if (!_looks.TryGetValue(move.Id, out var style)) _looks[move.Id] = style = MoveLook.Read(Game, move);
        return style;
    }

    internal void ToggleEffects()
    {
        _toggle = 1.4f;
        _shake = 0;
    }

    private void ResetEffects()
    {
        _cues.Clear();
        Game.Silence();
        _shake = _phase = _toggle = Game.Lens.HOffset = Game.Lens.VOffset = 0;
    }

    private void Enqueue(Cue cue)
    {
        if (_cues.Count >= 96) _cues.RemoveAt(0);
        _cues.Add(cue);
    }

    private void MoveFeedback(SkillEvent e, Vector3 from, Vector3 to, HitDetail hit)
    {
        if (!Game.CurrentData.Moves.TryGetValue(e.MoveId, out var move)) return;
        var look = Look(move);
        var world = Game.World;
        int slot = e.Slot;
        var cast = world.Units[slot].Skills.Cast;
        switch (e.Action)
        {
            case "play_telegraph":
                Game.Sound("charge", 1.15f - look.Strength * .2f, -25);
                return;
            case "hit" when e.Target is int victim:
                var unit = world.Units[victim];
                if (hit.Type != null && hit.Type != move.Base.Type) look = look with { Hue = Element(hit.Type).Tint };
                var center = Main.Point(unit) + Vector3.Up * (unit.IsDynamaxed ? 2.1f : 1);
                Enqueue(new(look, "impact", from, center, .76f, victim, e.Damage, hit, unit)
                    { Age = -hit.Strike * .055f });
                return;
            case "heal":
                Enqueue(new(look, "heal", from, from, .85f, slot, e.Damage));
                return;
            case "projectile":
                Enqueue(new(look, "trail", from, to, .12f, slot));
                return;
            case "warn": case "end_recovery": case "dive": case "switch": return;
            case "lunge":
                Enqueue(new(look, "lunge", new(e.Point.X * .001f, from.Y, e.Point.Z * .001f), from, .24f, slot));
                Game.Sound("dash", 1.1f + look.Strength * .12f, -20);
                Game.Fighters[slot].Light(look.Hue, Game.Reduced ? .22f : .65f);
                Game.Fighters[slot].TriggerAction("lunge", from - new Vector3(e.Point.X * .001f, from.Y, e.Point.Z * .001f));
                return;
            case "takeoff": case "vanish": case "guard": case "restore": case "apply_field":
            case "apply_status": case "counter": case "blink": case "land": case "dash":
            case "apply_damage": case "launch": case "spawn_hitbox": break;
            default: return;
        }
        if (cast != null && cast.Move.Id == e.MoveId)
        {
            var wheel = cast.Wheel;
            if (e.Action == "dash")
            {
                to = from;
                from = new(wheel.Origin.X * .001f, from.Y, wheel.Origin.Z * .001f);
            }
            else if (wheel.Shape.Mode is "line_skillshot" or "cone_sector" or "auto_lock_range" && e.Point == wheel.Center)
            {
                var point = wheel.Along(world.ClearRange(wheel));
                to = new(point.X * .001f, from.Y, point.Z * .001f);
            }
            else if (wheel.Shape.Mode is "self_ring" or "self_instant" && e.Point == wheel.Center) to = from;
        }
        // A successful contact has a more accurate end point than the reticle.
        foreach (var contact in world.Events)
            if (contact.Action == "hit" && contact.Slot == slot && contact.MoveId == e.MoveId &&
                contact.Target is int index && move.Targeting.Mode != "self_ring")
            {
                to = Main.Point(world.Units[index]) + Vector3.Up;
                break;
            }
        if (e.MoveId == "thunder") from = to + Vector3.Up * 7;
        if (e.Action == "launch") to = from;
        string animKind = move.Base.Category == "Status" ? "status"
            : move.Realtime.Archetype is "melee_strike" or "dash_attack" ? "melee" : "ranged";
        Game.Fighters[slot].TriggerAction(animKind, to - from);
        Game.Fighters[slot].Light(look.Hue, Game.Reduced ? .24f : look.Strength);
        string sound = look.Kind switch
        {
            "guard" or "prism" => "shield", "heal" or "aura" or "field" => "chime",
            "bolt" => "spark", "flare" or "torrent" or "wind" => "rush", _ => "swing"
        };
        Game.Sound(sound, 1.22f - .24f * look.Strength, -20);
        bool area = move.Targeting.Mode == "self_ring";
        if (area && look.Kind is "flare" or "torrent" or "frost" or "beam" or "bolt" or "meteor" or "mist" or "drain")
        {
            foreach (var contact in world.Events)
                if (contact.Action == "hit" && contact.Slot == slot && contact.MoveId == e.MoveId && contact.Target is int index)
                    Enqueue(new(look, "release", from, Main.Point(world.Units[index]) + Vector3.Up, look.Duration, slot));
        }
        Enqueue(new(look, "release", from, to, look.Duration, slot, Radius: area ? (float)move.Targeting.Radius : 0));
    }

    private void Impact(Cue cue)
    {
        if (Game.World.Units[cue.Slot] != cue.Victim) return;
        var hit = cue.Hit;
        var look = cue.Look;
        float gain = (hit.Critical ? 1.28f : 1) * (hit.Effectiveness > 1 ? 1.26f : hit.Effectiveness < 1 ? .64f : 1);
        var direction = (cue.To - cue.From) with { Y = 0 };
        if (direction.LengthSquared() < .01f) direction = (cue.Slot & 1) == 1 ? Vector3.Right : Vector3.Left;
        var view = Game.Fighters[cue.Slot];
        view.Impact(Game.DisplayPoint(cue.Slot), direction, look.Hold, look.Strength * gain, Game.Reduced);
        view.Light(look.Hue, Game.Reduced ? .3f : gain * look.Strength);
        if (!Game.Reduced) _shake = Mathf.Max(_shake, Mathf.Min(.75f, look.Shake * gain));
        string sound = hit.Critical ? "critical" : gain * look.Strength > 1.18f ? "heavy" : "hit";
        Game.Sound(sound, 1.16f - look.Strength * .23f + hit.Strike * .045f, hit.Count > 1 ? -16 : -12);
    }

    private void UpdateEffects(float dt)
    {
        for (int i = _cues.Count - 1; i >= 0; i--)
        {
            var cue = _cues[i];
            cue.Age += dt;
            if (cue.Age >= cue.Life) _cues.RemoveAt(i);
            else if (cue.Age >= 0 && !cue.Started)
            {
                cue.Started = true;
                if (cue.Phase == "impact") Impact(cue);
            }
        }
    }

    internal void UpdateShake(float dt)
    {
        _toggle = Mathf.Max(0, _toggle - dt);
        _phase += dt * 127;
        _shake = Mathf.Max(0, _shake - dt * 4);
        Game.Lens.HOffset = Mathf.Sin(_phase) * _shake * .17f;
        Game.Lens.VOffset = Mathf.Cos(_phase * 1.7f) * _shake * .105f;
    }
}
