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
        if (move.Vfx.TryGetProperty("preset", out var preset) && preset.ValueKind != JsonValueKind.String)
            throw Error("vfx.preset must be a string");
        if (move.EnvironmentModifiers.Any(m => m.ValueKind != JsonValueKind.Object))
            throw Error("environmentModifiers must contain objects");
        foreach (var bonus in move.Verticality.BonusAgainstStates)
            if (bonus.ValueKind != JsonValueKind.Object || bonus.EnumerateObject().Count() != 2 ||
                !bonus.TryGetProperty("state", out var state) || state.ValueKind != JsonValueKind.String ||
                !bonus.TryGetProperty("damageMultiplier", out var scale) || scale.ValueKind != JsonValueKind.Number ||
                !double.IsFinite(scale.GetDouble()) || scale.GetDouble() < 0)
                throw Error("invalid verticality.bonusAgainstStates");

        bool counter = false, flying = false;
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
                case "takeoff" when !flying && dive == null:
                    Number("height", .001, 1000); flying = true; break;
                case "dive" when flying && dive == null: dive = at; break;
                case "land" when flying && at > dive: flying = false; break;
                default: throw Bad("unknown action or invalid flight sequence");
            }
        }
        if (flying) throw Error("timeline requires dive and land");
        if (counter != (move.Archetype == "counter_stance"))
            throw Error("counter_stance requires the suckerpunch counter action");
    }
}
