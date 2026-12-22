using System.Text.Json;

namespace PokeFight.Core.Data;

// Extra execution checks for the authoring tools. The registry can also load partial study fixtures.
public static class MoveDiagnostics
{
    public static void ValidateForBattle(RealtimeMoveDef move)
    {
        InvalidDataException Error(string field) => new($"{move.Id}: {field}");
        var shape = move.Targeting;
        if (move.CooldownSec > 86400 || move.ChargeTimeSec > 86400 || shape.Range > 1000 ||
            shape.Radius > 1000 || shape.ScatterRadius > 1000 || !double.IsFinite(shape.AccuracyScaleFactor) ||
            !double.IsFinite(move.Doubles.SpreadMultiplier))
            throw Error("unsafe timing or targeting value");
        void Limit(string field, double min, double max, bool integer = false)
        {
            if (move.Vfx.TryGetProperty(field, out var v) && (v.ValueKind != JsonValueKind.Number ||
                !v.TryGetDouble(out var n) || n < min || n > max || integer && !v.TryGetInt32(out _)))
                throw Error($"invalid vfx.{field}");
        }
        Limit("beats", 1, 10, true);
        Limit("durationFrames", 6, 120, true);
        Limit("batch", 1, 3, true);
        Limit("rank", 1, 100000, true);
        Limit("intensity", .1, 2);
        Limit("hitstopSec", 0, .05);
        Limit("cameraShake", 0, 1);
        if (move.Vfx.TryGetProperty("preset", out var preset) &&
            (preset.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(preset.GetString())))
            throw Error("vfx.preset must be a non-empty string");
        if (move.Vfx.TryGetProperty("texture", out var texture) &&
            (texture.ValueKind != JsonValueKind.String || texture.GetString() is not { Length: > 0 } key ||
             key.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_'))))
            throw Error("vfx.texture must be a manifest key");
        if (move.Vfx.TryGetProperty("dynamicLightColor", out var color) &&
            (color.ValueKind != JsonValueKind.String || color.GetString() is not { Length: 7 } hex ||
             hex[0] != '#' || !hex.Skip(1).All(char.IsAsciiHexDigit)))
            throw Error("invalid vfx.dynamicLightColor");
        if (move.EnvironmentModifiers.Any(m => m.ValueKind != JsonValueKind.Object))
            throw Error("environmentModifiers must contain objects");
        foreach (var bonus in move.Verticality.BonusAgainstStates)
            if (bonus.ValueKind != JsonValueKind.Object || bonus.EnumerateObject().Count() != 2 ||
                !bonus.TryGetProperty("state", out var state) || state.ValueKind != JsonValueKind.String ||
                !bonus.TryGetProperty("damageMultiplier", out var scale) || scale.ValueKind != JsonValueKind.Number ||
                !double.IsFinite(scale.GetDouble()) || scale.GetDouble() < 0)
                throw Error("invalid verticality.bonusAgainstStates");

        bool counter = false, flying = false, vanished = false;
        double? dive = null;
        for (int i = 0; i < move.Timeline.Length; i++)
        {
            var step = move.Timeline[i];
            string action = step.GetProperty("action").GetString()!;
            double at = step.GetProperty("atSec").GetDouble();
            InvalidDataException Bad(string message) => Error($"timeline[{i}] {action}: {message}");
            double Number(string name, double minimum = 0, double maximum = 86400)
            {
                if (!step.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number ||
                    !value.TryGetDouble(out double n) || n < minimum || n > maximum)
                    throw Bad($"expected {name} in [{minimum}, {maximum}]");
                return n;
            }

            if (at > 86400 || action != "play_telegraph" && at < move.ChargeTimeSec)
                throw Bad("invalid time relative to release");
            if ((i == move.Timeline.Length - 1) != (action == "end_recovery"))
                throw Bad("expected one final end_recovery");
            switch (action)
            {
                case "play_telegraph": case "apply_field": case "apply_damage": case "apply_status":
                case "dash": case "end_recovery": break;
                case "launch": Number("speed", .06, 1000); break;
                case "spawn_hitbox": Number("expandSpeed", .06, 1000); break;
                case "warn": Number("sunExtraSec"); Number("sunRadiusScale", 0, 1000); break;
                case "guard": Number("durationSec", .001); Number("repeatWindowSec"); break;
                case "counter":
                    if (counter || move.Id != "suckerpunch" ||
                        at + Number("durationSec", .001) > move.Timeline[^1].GetProperty("atSec").GetDouble() + 1e-8)
                        throw Bad("invalid suckerpunch counter window");
                    Number("invulnerableSec"); Number("behind", 0, 1000);
                    counter = true;
                    break;
                case "restore": Number("fraction", .001, 1); break;
                case "vanish" when !flying && !vanished && move.Id is "dig" or "dive" or "phantomforce" or "shadowforce":
                    vanished = true; break;
                case "land" when vanished: vanished = false; break;
                case "takeoff" when !flying && !vanished && dive == null:
                    Number("height", .001, 1000); flying = true; break;
                case "dive" when flying && dive == null: dive = at; break;
                case "land" when flying && at > dive: flying = false; break;
                default: throw Bad("unknown action or invalid flight sequence");
            }
        }
        if (flying || vanished) throw Error("timeline requires dive and land");
        if (counter != (move.Archetype == "counter_stance"))
            throw Error("counter_stance requires the suckerpunch counter action");
    }
}
